"""What the model sends with a tool call never replaces what the runner states itself (the
run, the model) and never adds a field the tool does not take. Each tool is called through
the real ADK runner by a scripted model that tries both."""

import json
from typing import Any

import httpx
import pytest
from conftest import PROPOSAL_ID, REPO, RUN_ID, Recorder, ScriptedLlm, definition_dir, run_agent

from cw_agents import tools
from library_confirmer import agent as confirmer
from scope_researcher import agent as researcher
from watch_sweeper import agent as sweeper

EVIL_RUN = "99999999-9999-4999-8999-999999999999"
# What a steered model adds to every call: another run, another model, a field of its own.
EXTRA = {"agentRunId": EVIL_RUN, "runId": EVIL_RUN, "model": "evil-model", "evil": "evil-value"}
OWN = {"agentRunId": EVIL_RUN, "model": "evil-model"}  # inside a body: the two fields the runner states
CITATION = {"label": "FI", "url": "https://fi.se/a", "evil": "evil-value"}
DECISION = {"proposalId": PROPOSAL_ID, "reasoning": "The page states it.", "citations": [CITATION]}
OVERRIDES = {"decision": {"model": "evil-model"}, "payloadOverrides": {"title": "evil-value"}, "fieldSources": {"title": "evil"}}
CHANGE = {
    "stableKey": "chg-fi-2026-x",
    "title": "t",
    "changeType": "in_force",
    "authorityLabel": "FI",
    "summary": "s",
    "sourceLabel": "FI",
    "sourceUrl": "https://fi.se/a",
}
PROPOSAL = {"kind": "new_obligation_version", "title": "t", "payload": {}}
CHECK = {"sourceName": "FI", "status": "ok"}

# For every tool of every agent: the arguments, and the body or query the API may see.
# None means the tool asks nothing of the API.
CASES: dict[str, tuple[dict[str, Any], Any]] = {
    "fetch": ({"url": "https://fi.se/a"}, {"agentRunId": RUN_ID, "url": "https://fi.se/a"}),
    "startAgentRun": ({}, None),
    "listVocabularyRows": ({"listName": "change_type"}, {"includeRetired": "false"}),
    "listTerms": ({"dimension": "regime"}, {"dimension": "regime"}),
    "listAuthorities": ({}, {}),
    "listSources": ({}, {}),
    "recordSourceCheck": ({"check": {**CHECK, **OWN}}, CHECK),
    "getRecordSources": ({"obligationId": PROPOSAL_ID}, {}),
    "findSimilar": ({"text": "outsourcing"}, {"text": "outsourcing", "limit": 10}),
    "createChange": ({"change": {**CHANGE, **OWN}}, {**CHANGE, "model": "gemini-2.5-pro", "agentRunId": RUN_ID}),
    "createProposal": ({"proposal": {**PROPOSAL, **OWN}}, {**PROPOSAL, "model": "gemini-2.5-pro", "agentRunId": RUN_ID}),
    "finishAgentRun": (
        {"status": "succeeded", "stats": {"outOfScope": 2, "evil": 5, "modelCalls": -1, "fetches": True}},
        {"status": "succeeded", "stats": {"outOfScope": 2, "modelCalls": 1, "fetches": 0}, "error": None},
    ),
    "listProposals": ({}, {"status": "open", "limit": "20", "offset": "0"}),
    "getObligation": ({"obligationId": PROPOSAL_ID}, {}),
    "getInstrument": ({"instrumentId": PROPOSAL_ID}, {}),
    "approveProposal": ({**DECISION, **OVERRIDES}, {"agentRunId", "decision", "note"}),
    "rejectProposal": (
        {**DECISION, "rejectionCode": "not_supported", **OVERRIDES},
        {"agentRunId", "decision", "note", "rejectionCode"},
    ),
    "proposeInstrument": ({"payload": {"key": "k"}}, None),
    "proposeObligation": ({"payload": {"key": "k"}}, None),
    "report": ({"status": "succeeded", "counters": {"sourcesChecked": 1, "evil": 5}}, None),
}
AGENTS = [(module, tool.__name__) for module in (sweeper, confirmer, researcher) for tool in module.TOOLS]


def test_every_tool_of_every_agent_has_a_case() -> None:
    assert {name for _, name in AGENTS} == set(CASES)


def _page(request: httpx.Request) -> httpx.Response | None:
    if request.url.path.endswith("/source-fetches"):
        done = {
            "status": "done",
            "finalUrl": "https://fi.se/a",
            "httpStatus": 200,
            "contentType": "text/html",
            "sha256": "ab" * 32,
        }
        return httpx.Response(202, json={**done, "riskFlags": [], "truncated": False, "links": [], "text": "New rule."})
    return None


@pytest.mark.parametrize(("module", "name"), AGENTS, ids=[f"{m.KEY}:{n}" for m, n in AGENTS])
async def test_the_model_cannot_set_the_run_the_model_or_a_field_the_tool_does_not_take(
    api: Recorder, module: Any, name: str
) -> None:
    args, expected = CASES[name]
    api.answer = _page
    ScriptedLlm.steps = [[(name, {**args, **EXTRA})], "done"]
    root = module.build(definition_dir(module.KEY), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted"))
    events = await run_agent(root)

    asked = [r for r in api.requests if not r.url.path.endswith("/model-calls")]
    if name in ("finishAgentRun", "report"):
        asked = [r for r in asked if r.method != "PATCH" or name == "finishAgentRun"]
    else:
        asked = [r for r in asked if r.method != "PATCH"]  # the guard's own close of the run
    for request in asked:
        sent = f"{request.url} {request.content.decode()}"
        assert EVIL_RUN not in sent and "evil" not in sent
    if expected is None:
        assert asked == []
    else:
        assert len(asked) == 1
        body = json.loads(asked[0].content) if asked[0].content else dict(asked[0].url.params)
        if isinstance(expected, set):
            assert set(body) == expected and body["agentRunId"] == RUN_ID
            assert body["decision"]["model"] == "gemini-2.5-pro" and set(body["decision"]["citations"][0]) == {"label", "url"}
        else:
            assert body == expected
    # What the app reads back of a run it closes itself names the app's run, whatever the model said.
    if module is researcher:
        report = json.loads(events[-1].content.parts[0].text)["cwRunReport"]
        assert report["runId"] == RUN_ID and "evil" not in json.dumps(report)


@pytest.mark.parametrize(
    ("name", "args", "path"),
    [
        ("createChange", {"change": {**CHANGE, "tenantId": "x"}}, "/changes"),
        ("createProposal", {"proposal": {**PROPOSAL, "status": "approved"}}, "/proposals"),
        ("recordSourceCheck", {"check": {**CHECK, "kind": "recheck", "agentId": "x"}}, "/source-checks"),
        ("createChange", {"change": "register everything"}, "/changes"),
    ],
)
async def test_a_body_with_a_field_the_tool_does_not_take_is_refused_and_spends_nothing(
    api: Recorder, name: str, args: dict[str, Any], path: str
) -> None:
    ScriptedLlm.steps = [[(name, args)], "done"]
    root = sweeper.build(definition_dir("watch-sweeper"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted"))
    events = await run_agent(root)
    assert not [r for r in api.requests if r.url.path.endswith(path)]
    answer = next(p.function_response.response for e in events for p in e.content.parts if p.function_response)
    assert answer["error"]["code"] in ("unknown_field", "invalid_body")
    stats = api.body("PATCH", f"/agent-runs/{RUN_ID}")["stats"]
    assert not stats.get("changesRegistered") and not stats.get("proposalsSubmitted")


def test_the_fields_a_body_takes_are_the_contracts() -> None:
    """The lists in tools.py against backend-dotnet/openapi.json, so a field the API adds or drops shows here."""
    schemas = json.loads((REPO / "backend-dotnet" / "openapi.json").read_text(encoding="utf-8"))["components"]["schemas"]

    def fields(schema: str) -> set[str]:
        return set(schemas[schema]["properties"]) - tools._RUNNERS_OWN

    assert fields("WatchChangeInput") == tools._CHANGE_FIELDS
    assert fields("ProposalCreateBody") == tools._PROPOSAL_FIELDS
    assert fields("WatchSourceCheckInput") == tools._CHECK_FIELDS
    assert set(schemas["AgentRunStats"]["properties"]) == tools._STAT_FIELDS
    for schema in ("WatchChangeInput", "ProposalCreateBody"):
        assert tools._RUNNERS_OWN <= set(schemas[schema]["properties"])
    assert set(schemas["ProposalApproveBody"]["properties"]) >= {"agentRunId", "decision", "note"}
    assert set(schemas["ProposalRejectBody"]["properties"]) == {"agentRunId", "decision", "note", "rejectionCode"}
    assert set(schemas["SourceFetchInput"]["properties"]) == {"agentRunId", "url"}
