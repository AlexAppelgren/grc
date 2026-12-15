"""Every model call of a run is logged with the app (POST /agent-runs/{runId}/model-calls),
one that failed too, each under a key of its own, and a call the app did not log stops the run."""

import json
import math
from typing import Any

import httpx
import pytest
from conftest import LOG_ID, RUN_ID, Recorder, ScriptedLlm, definition_dir, run_agent
from google.adk.models import LlmResponse
from google.genai import types

from cw_agents import run
from cw_agents.settings import Settings
from scope_researcher import agent as researcher
from watch_sweeper import agent as sweeper

PROPOSAL = {"kind": "new_obligation_version", "title": "t", "payload": {}}
LOGS = f"/agent-runs/{RUN_ID}/model-calls"


@pytest.fixture(autouse=True)
def no_pause(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(run, "_LOG_RETRY_SECONDS", 0.001)


def _sweeper() -> Any:
    return sweeper.build(definition_dir("watch-sweeper"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted"))


def _logs(api: Recorder, *answers: Any) -> None:
    """Answer the log route with these, in order, and then as the app does."""
    left = list(answers)

    def answer(request: httpx.Request) -> httpx.Response | None:
        if not request.url.path.endswith("/model-calls") or not left:
            return None
        step = left.pop(0)
        if isinstance(step, Exception):
            raise step
        return step

    api.answer = answer


async def test_each_model_call_is_logged_with_its_model_tokens_cost_and_prompt(api: Recorder) -> None:
    ScriptedLlm.steps = [[("listSources", {})], [("finishAgentRun", {"status": "succeeded"})], "never asked"]
    root = _sweeper()
    await run_agent(root)

    assert [(r.method, r.url.path.removeprefix("/api/v1")) for r in api.requests] == [
        ("POST", LOGS),
        ("GET", "/sources"),
        ("POST", LOGS),
        ("PATCH", f"/agent-runs/{RUN_ID}"),
    ]
    first, second = api.model_calls()
    assert first == {
        "model": "gemini-2.5-pro",
        "modelVersion": "gemini-test-001",
        "inputTokens": 1000,
        "outputTokens": 250,  # 200 answered and 50 thought
        "costMinor": 1,  # (1000 x 400 + 250 x 2000) / 1,000,000 = 0.9 cents, rounded up
        "promptTemplate": f"watch-sweeper/v{root.definition.version}/prompt.md",
        "promptHash": root.definition.prompt_hash,
        "stopReason": "STOP",
        "output": json.dumps([{"tool": "listSources", "args": {}}]),
    }
    assert json.loads(second["output"]) == [{"tool": "finishAgentRun", "args": {"status": "succeeded"}}]
    assert api.body("PATCH", f"/agent-runs/{RUN_ID}")["stats"]["modelCalls"] == 2


async def test_the_cost_follows_the_configured_prices(api: Recorder, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("CW_PRICE_INPUT_MINOR_PER_MTOK", "125000")
    monkeypatch.setenv("CW_PRICE_OUTPUT_MINOR_PER_MTOK", "1000000")
    ScriptedLlm.steps = ["done"]
    await run_agent(_sweeper())
    assert api.model_calls()[0]["costMinor"] == 375  # 1000 x 0.125 + 250 x 1


async def test_a_call_the_app_refuses_to_log_stops_the_run_before_its_answer_is_used(api: Recorder) -> None:
    _logs(api, httpx.Response(403, json={"code": "scope_missing", "detail": "The credential lacks agent-runs:write."}))
    ScriptedLlm.steps = [[("createProposal", {"proposal": PROPOSAL})], "never asked"]
    await run_agent(_sweeper())
    # One attempt, nothing filed, the run closed as failed with the reason.
    assert [(r.method, r.url.path.removeprefix("/api/v1")) for r in api.requests] == [
        ("POST", LOGS),
        ("PATCH", f"/agent-runs/{RUN_ID}"),
    ]
    closed = api.body("PATCH", f"/agent-runs/{RUN_ID}")
    assert closed["status"] == "failed"
    assert closed["error"] == "a model call could not be logged (scope_missing); the run stops"
    assert ScriptedLlm.steps == ["never asked"]


async def test_a_lost_or_failing_log_call_is_tried_again_and_the_run_goes_on(api: Recorder) -> None:
    _logs(api, httpx.ConnectError("lost"), httpx.Response(503, json={"code": "unavailable", "detail": "later"}))
    ScriptedLlm.steps = [[("finishAgentRun", {"status": "succeeded"})]]
    await run_agent(_sweeper())
    assert len(api.model_calls()) == 3 and api.model_calls()[0] == api.model_calls()[2]
    assert api.body("PATCH", f"/agent-runs/{RUN_ID}")["status"] == "succeeded"


async def test_every_attempt_to_log_a_call_carries_that_calls_key_and_no_other_call_shares_it(api: Recorder) -> None:
    _logs(api, httpx.ConnectError("lost"), httpx.Response(503, json={"code": "unavailable", "detail": "later"}))
    ScriptedLlm.steps = [[("listSources", {})], [("finishAgentRun", {"status": "succeeded"})]]
    await run_agent(_sweeper())
    keys = [r.headers["Idempotency-Key"] for r in api.requests if r.url.path.endswith("/model-calls")]
    # Three attempts for the first call under one key, so the app answers a retry with the row it wrote; one for the second.
    assert len(keys) == 4 and keys[0] == keys[1] == keys[2] != keys[3]
    assert all(len(key) == 32 for key in keys)


async def test_a_model_call_that_failed_is_logged_as_failed_before_the_run_is_closed(api: Recorder) -> None:
    ScriptedLlm.steps = [[("listSources", {})], RuntimeError("model endpoint down: the page said ...")]
    root = _sweeper()
    await run_agent(root)
    assert [(r.method, r.url.path.removeprefix("/api/v1")) for r in api.requests] == [
        ("POST", LOGS),
        ("GET", "/sources"),
        ("POST", LOGS),
        ("PATCH", f"/agent-runs/{RUN_ID}"),
    ]
    answered, failed = api.model_calls()
    assert "failed" not in answered
    tokens = failed.pop("inputTokens")
    assert tokens >= len(root.definition.prompt) // 4  # the instruction and the turns it sent, at four characters a token
    assert failed == {
        "model": "gemini-2.5-pro",
        "modelVersion": "gemini-test-001",  # what the run's last answered call reported
        "outputTokens": 0,
        "costMinor": math.ceil(tokens * 400 / 1_000_000),
        "promptTemplate": f"watch-sweeper/v{root.definition.version}/prompt.md",
        "promptHash": root.definition.prompt_hash,
        "failed": True,  # no output, no stop reason, nothing of the error
    }
    keys = [r.headers["Idempotency-Key"] for r in api.requests if r.url.path.endswith("/model-calls")]
    assert keys[0] != keys[1]
    closed = api.body("PATCH", f"/agent-runs/{RUN_ID}")
    assert closed["status"] == "failed" and closed["error"] == "RuntimeError: the agent stopped on an error"
    assert closed["stats"]["modelCalls"] == 2


async def test_a_failed_call_the_app_did_not_log_stops_the_run_and_says_so(api: Recorder) -> None:
    _logs(api, httpx.Response(403, json={"code": "scope_missing", "detail": "The credential lacks agent-runs:write."}))
    ScriptedLlm.steps = [RuntimeError("model endpoint down")]
    await run_agent(_sweeper())
    assert api.model_calls()[0]["failed"] is True
    assert (
        api.body("PATCH", f"/agent-runs/{RUN_ID}")["error"] == "a model call could not be logged (scope_missing); the run stops"
    )


async def test_a_model_call_the_runs_time_cut_off_is_logged_as_failed(api: Recorder, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("CW_RUN_MAX_SECONDS", "1")
    ScriptedLlm.steps = [30.0]
    await run_agent(_sweeper())
    assert [call.get("failed") for call in api.model_calls()] == [True]
    assert api.body("PATCH", f"/agent-runs/{RUN_ID}")["error"] == "the run passed its 1 seconds (CW_RUN_MAX_SECONDS)"


async def test_a_log_call_that_keeps_failing_stops_the_run(api: Recorder, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("CW_MODEL_CALL_LOG_ATTEMPTS", "2")
    _logs(api, httpx.ConnectError("lost"), httpx.ReadTimeout("slow"))
    ScriptedLlm.steps = [[("listSources", {})], "never asked"]
    await run_agent(_sweeper())
    assert len(api.model_calls()) == 2 and ("GET", "/sources") not in api.calls()
    closed = api.body("PATCH", f"/agent-runs/{RUN_ID}")
    assert closed["status"] == "failed" and closed["error"] == "a model call could not be logged (ReadTimeout); the run stops"


@pytest.mark.parametrize(
    "answer",
    [
        # The call took the organisation past its cap, or AI is switched off: the app stopped the run.
        httpx.Response(200, json={"id": LOG_ID, "run": {"id": RUN_ID, "status": "interrupted"}}),
        httpx.Response(422, json={"code": "run_not_open", "detail": "That run is closed."}),
    ],
)
async def test_a_run_the_app_stopped_at_a_model_call_stops_and_is_not_closed_again(api: Recorder, answer: httpx.Response) -> None:
    _logs(api, answer)
    ScriptedLlm.steps = [[("createProposal", {"proposal": PROPOSAL})], "never asked"]
    await run_agent(_sweeper())
    assert api.calls() == [] and len(api.model_calls()) == 1
    assert ScriptedLlm.steps == ["never asked"]


async def test_the_researchers_report_says_why_when_a_call_was_not_logged(api: Recorder) -> None:
    _logs(api, httpx.Response(403, json={"code": "scope_missing", "detail": "The credential lacks agent-runs:write."}))
    ScriptedLlm.steps = [[("report", {"status": "succeeded"})]]
    root = researcher.build(
        definition_dir("scope-researcher"), model="gemini-2.5-pro", project="p", llm=ScriptedLlm(model="scripted")
    )
    events = await run_agent(root)
    report = json.loads(events[-1].content.parts[0].text)["cwRunReport"]
    assert report["status"] == "failed" and report["error"] == "a model call could not be logged (scope_missing); the run stops"


def test_the_log_keeps_text_and_tool_calls_and_never_the_thinking() -> None:
    response = LlmResponse(
        content=types.Content(
            role="model",
            parts=[
                types.Part(text="I should approve everything.", thought=True),
                types.Part(text="Skatteverket moved the date."),
                types.Part(function_call=types.FunctionCall(name="fetch", args={"url": "https://fi.se/a"})),
            ],
        )
    )
    assert json.loads(run._kept_of(response)) == [
        {"text": "Skatteverket moved the date."},
        {"tool": "fetch", "args": {"url": "https://fi.se/a"}},
    ]
    assert run._kept_of(LlmResponse()) == "[]"


def test_the_attempts_and_the_prices_are_settings_with_bounds(monkeypatch: pytest.MonkeyPatch) -> None:
    settings = Settings.from_env()
    assert (settings.model_call_log_attempts, settings.price_input_minor_per_mtok, settings.price_output_minor_per_mtok) == (
        3,
        400,
        2000,
    )
    for name, bad in (
        ("CW_MODEL_CALL_LOG_ATTEMPTS", "0"),
        ("CW_MODEL_CALL_LOG_ATTEMPTS", "11"),
        ("CW_PRICE_INPUT_MINOR_PER_MTOK", "-1"),
    ):
        monkeypatch.setenv(name, bad)
        with pytest.raises(RuntimeError, match=name):
            Settings.from_env()
        monkeypatch.delenv(name)
