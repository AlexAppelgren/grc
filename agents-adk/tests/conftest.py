"""A scripted model and a recorded agent API, so a whole run executes offline: the real
ADK runner, the real tools and guard, no network and no model endpoint."""

import asyncio
import json
import sys
from collections.abc import AsyncGenerator, Callable
from pathlib import Path
from typing import Any, ClassVar

import httpx
import pytest
from google.adk.models import BaseLlm, LlmRequest, LlmResponse
from google.genai import types

ROOT = Path(__file__).resolve().parents[1]
REPO = ROOT.parent
sys.path.insert(0, str(ROOT))

from cw_agents.api import MachineApi  # noqa: E402
from cw_agents.run import use_api  # noqa: E402
from cw_agents.settings import Settings  # noqa: E402

RUN_ID = "11111111-1111-4111-8111-111111111111"
PROPOSAL_ID = "22222222-2222-4222-8222-222222222222"
LOG_ID = "55555555-5555-4555-8555-555555555555"


def definition_dir(key: str) -> Path:
    versions = sorted((REPO / "backend" / "agents" / key).glob("v*"), key=lambda p: int(p.name[1:]))
    return versions[-1]


@pytest.fixture(autouse=True)
def env(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("CW_API_BASE_URL", "https://cw.internal.example/api/v1")
    monkeypatch.setenv("MACHINE_AUDIENCE", "https://cw.internal.example/api")


class Recorder:
    def __init__(self, answer: Callable[[httpx.Request], httpx.Response] | None = None) -> None:
        self.requests: list[httpx.Request] = []
        self.answer = answer

    def __call__(self, request: httpx.Request) -> httpx.Response:
        self.requests.append(request)
        if self.answer:
            response = self.answer(request)
            if response is not None:
                return response
        if request.url.path.endswith("/model-calls"):
            return httpx.Response(200, json={"id": LOG_ID, "run": {"id": RUN_ID, "status": "running"}})
        return httpx.Response(200, json={"ok": True})

    def calls(self) -> list[tuple[str, str]]:
        """What the run asked of the API, without the log row of each model call."""
        return [(r.method, r.url.path.removeprefix("/api/v1")) for r in self.requests if not r.url.path.endswith("/model-calls")]

    def model_calls(self) -> list[dict[str, Any]]:
        return [json.loads(r.content) for r in self.requests if r.url.path.endswith("/model-calls")]

    def body(self, method: str, suffix: str) -> dict[str, Any]:
        for r in self.requests:
            if r.method == method and r.url.path.endswith(suffix):
                return json.loads(r.content)
        raise AssertionError(f"no {method} {suffix}")


@pytest.fixture
def api() -> Recorder:
    recorder = Recorder()
    use_api(MachineApi(Settings.from_env(), token_source=lambda audience: "id-token", transport=httpx.MockTransport(recorder)))
    return recorder


class ScriptedLlm(BaseLlm):
    """Answers each model call with the next scripted step: a list of function calls, a
    text, an exception to raise, or a number of seconds to take."""

    steps: ClassVar[list[Any]] = []

    async def generate_content_async(self, llm_request: LlmRequest, stream: bool = False) -> AsyncGenerator[LlmResponse, None]:
        step = self.steps.pop(0) if self.steps else "done"
        if isinstance(step, Exception):
            raise step
        if isinstance(step, float):  # a model call that takes this many seconds
            await asyncio.sleep(step)
            step = "done"
        if isinstance(step, str):
            parts = [types.Part(text=step)]
        else:
            parts = [types.Part(function_call=types.FunctionCall(name=name, args=args)) for name, args in step]
        yield LlmResponse(
            content=types.Content(role="model", parts=parts),
            model_version="gemini-test-001",
            finish_reason=types.FinishReason.STOP,
            usage_metadata=types.GenerateContentResponseUsageMetadata(
                prompt_token_count=1000, candidates_token_count=200, thoughts_token_count=50
            ),
        )


def start_message(root: Any, **changed: Any) -> str:
    """The message the app starts a run with, as AgentsCore.Instructions builds it."""
    start = {
        "runId": RUN_ID,
        "agent": root.definition.key,
        "agentVersion": str(root.definition.version),
        "trigger": "schedule",
        "model": root.model_name,
        "scope": {"jurisdictions": ["eu", "se"]},
        "request": None,
    }
    return json.dumps({**start, **changed})


async def run_agent(root: Any, message: str | None = None, earlier: list[Any] | None = None) -> list[Any]:
    from google.adk.runners import InMemoryRunner

    runner = InMemoryRunner(agent=root, app_name="cw-test")
    session = await runner.session_service.create_session(app_name="cw-test", user_id="app")
    for event in earlier or []:
        await runner.session_service.append_event(session, event)
    text = start_message(root) if message is None else message
    events = []
    async for event in runner.run_async(
        user_id="app", session_id=session.id, new_message=types.Content(role="user", parts=[types.Part(text=text)])
    ):
        events.append(event)
    return events
