import json

import httpx
import pytest
import yaml
from conftest import PROPOSAL_ID, RUN_ID, Recorder, ScriptedLlm, definition_dir, run_agent

from cw_agents.api import ApiError
from cw_agents.run import Definition
from library_confirmer import agent as confirmer
from scope_researcher import agent as researcher
from watch_sweeper import agent as sweeper

CITATION = [{"label": "FI regulation page", "url": "https://fi.se/en/our-registers/"}]


@pytest.mark.parametrize("module", [sweeper, confirmer, researcher])
def test_tools_are_exactly_the_definitions_tools(module) -> None:
    spec = yaml.safe_load((definition_dir(module.KEY) / "definition.yaml").read_text(encoding="utf-8"))
    assert {fn.__name__ for fn in module.TOOLS} == {tool["name"] for tool in spec["tools"]}


def test_proposer_and_confirmer_cannot_reach_each_others_doors() -> None:
    proposer = {fn.__name__ for fn in sweeper.TOOLS}
    decider = {fn.__name__ for fn in confirmer.TOOLS}
    assert "createProposal" in proposer and not proposer & {"approveProposal", "rejectProposal"}
    assert "createProposal" not in decider and {"approveProposal", "rejectProposal"} <= decider


def test_prompt_is_the_body_after_the_header() -> None:
    definition = Definition.load(definition_dir("library-confirmer"))
    assert definition.prompt.startswith("You are the confirming agent")
    assert definition.opens_run and definition.budgets["max_decisions_per_run"] == 50
    assert not Definition.load(definition_dir("scope-researcher")).opens_run


async def test_a_confirmer_run_opens_decides_and_closes(api: Recorder) -> None:
    ScriptedLlm.steps = [
        [("startAgentRun", {})],
        [("approveProposal", {"proposalId": PROPOSAL_ID, "reasoning": "The page states it.", "citations": CITATION})],
        [("finishAgentRun", {"status": "succeeded", "stats": {"modelCalls": 0}})],
        "Finished.",
    ]
    root = confirmer.build(
        definition_dir("library-confirmer"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted")
    )
    await run_agent(root)

    assert api.calls() == [
        ("POST", "/agent-runs"),
        ("POST", f"/proposals/{PROPOSAL_ID}/approve"),
        ("PATCH", f"/agent-runs/{RUN_ID}"),
    ]
    assert api.requests[0].headers["Authorization"] == "Bearer id-token"
    opened = api.body("POST", "/agent-runs")
    assert opened == {"agent": "library-confirmer", "model": "gemini-2.5-pro", "pipelineVersion": "library-confirmer-v5"}
    decision = api.body("POST", "/approve")
    assert decision["agentRunId"] == RUN_ID
    assert decision["decision"]["modelVersion"] == "gemini-test-001"
    assert decision["decision"]["promptTemplate"] == "library-confirmer/v5/prompt.md"
    assert len(decision["decision"]["promptHash"]) == 64
    closed = api.body("PATCH", f"/agent-runs/{RUN_ID}")
    # The model said 0 model calls; the guard's own count wins.
    assert closed["status"] == "succeeded" and closed["stats"]["modelCalls"] == 3


async def test_a_failure_still_closes_the_run_as_failed(api: Recorder) -> None:
    ScriptedLlm.steps = [RuntimeError("model endpoint down")]
    root = sweeper.build(definition_dir("watch-sweeper"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted"))
    await run_agent(root)
    closed = api.body("PATCH", f"/agent-runs/{RUN_ID}")
    assert closed["status"] == "failed" and "RuntimeError" in closed["error"]
    assert "model endpoint down" not in closed["error"]  # no raw error text leaves the runner


async def test_the_model_call_budget_ends_the_run(api: Recorder) -> None:
    root = sweeper.build(definition_dir("watch-sweeper"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted"))
    root.definition.budgets["max_model_calls_per_run"] = 2
    ScriptedLlm.steps = [[("listSources", {})], [("listAuthorities", {})], [("listSources", {})]]
    await run_agent(root)
    closed = api.body("PATCH", f"/agent-runs/{RUN_ID}")
    assert closed["status"] == "failed" and "max_model_calls_per_run" in closed["error"]
    assert closed["stats"]["modelCalls"] == 2


async def test_a_run_the_server_closed_is_not_closed_again(api: Recorder) -> None:
    api.answer = lambda r: (
        httpx.Response(409, json={"code": "run_finished", "detail": "closed"}) if r.url.path.endswith("/sources") else None
    )
    ScriptedLlm.steps = [[("listSources", {})], "never reached"]
    root = sweeper.build(definition_dir("watch-sweeper"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted"))
    await run_agent(root, message=json.dumps({"runId": RUN_ID}))
    assert api.calls() == [("GET", "/sources")]  # took the app's run, opened none, closed none


async def test_proposals_carry_the_run_and_an_idempotency_key(api: Recorder) -> None:
    proposal = {"kind": "new_obligation_version", "title": "t", "payload": {}}
    ScriptedLlm.steps = [[("createProposal", {"proposal": proposal})], [("createProposal", {"proposal": proposal})], "done"]
    root = sweeper.build(definition_dir("watch-sweeper"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted"))
    await run_agent(root, state={"run_id": RUN_ID})
    posts = [r for r in api.requests if r.url.path.endswith("/proposals")]
    assert len(posts) == 2 and posts[0].headers["Idempotency-Key"] == posts[1].headers["Idempotency-Key"]
    assert json.loads(posts[0].content)["agentRunId"] == RUN_ID


async def test_model_input_never_reaches_a_path_unchecked(api: Recorder) -> None:
    ScriptedLlm.steps = [
        [("getObligation", {"obligationId": "../../admin"})],
        [("listVocabularyRows", {"listName": "x/../../y"})],
        "done",
    ]
    root = confirmer.build(
        definition_dir("library-confirmer"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted")
    )
    await run_agent(root, state={"run_id": RUN_ID})
    assert [c for c in api.calls() if c[0] == "GET"] == []


async def test_the_researcher_writes_nothing_and_reports_its_events(api: Recorder) -> None:
    ScriptedLlm.steps = [
        [("proposeObligation", {"payload": {"title": "Report incidents", "fieldSources": {"title": "https://fi.se/x"}}})],
        [("report", {"status": "succeeded", "counters": {"sourcesChecked": 2}})],
        "done",
    ]
    root = researcher.build(
        definition_dir("scope-researcher"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted")
    )
    events = await run_agent(root, state={"run_id": RUN_ID})
    assert api.calls() == []
    last = json.loads(events[-1].content.parts[0].text)["cwRunReport"]
    assert last["runId"] == RUN_ID and last["status"] == "succeeded"
    assert last["proposals"][0]["kind"] == "new_obligation"
    assert last["counters"]["sourcesChecked"] == 2 and last["counters"]["modelCalls"] == 3


async def test_the_researcher_never_opens_a_run(api: Recorder) -> None:
    ScriptedLlm.steps = ["done"]
    root = researcher.build(
        definition_dir("scope-researcher"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted")
    )
    with pytest.raises(RuntimeError, match="opened by the app"):
        await run_agent(root)
    assert api.calls() == []


def test_api_errors_reach_the_model_as_codes() -> None:
    assert ApiError(422, "unknown_key", "no such key").for_model() == {
        "error": {"status": 422, "code": "unknown_key", "detail": "no such key"}
    }
