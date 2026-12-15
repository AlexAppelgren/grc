"""A scripted model and a recorded agent API, so a whole run executes offline: the real
ADK runner, the real tools and guard, no network and no model endpoint."""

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


def definition_dir(key: str) -> Path:
    versions = sorted((REPO / "backend" / "agents" / key).glob("v*"), key=lambda p: int(p.name[1:]))
    return versions[-1]


@pytest.fixture(autouse=True)
def env(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("CW_API_BASE_URL", "https://cw.internal.example/api/v1")
    monkeypatch.setenv("MACHINE_AUDIENCE", "https://cw.internal.example/api")
    monkeypatch.setenv("CW_EGRESS_PROXY_URL", "http://10.20.2.2:8888")
    monkeypatch.setenv("CW_FETCH_ALLOWED_HOSTS", "fi.se,eur-lex.europa.eu")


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
        if request.method == "POST" and request.url.path.endswith("/agent-runs"):
            return httpx.Response(201, json={"id": RUN_ID, "status": "running"})
        return httpx.Response(200, json={"ok": True})

    def calls(self) -> list[tuple[str, str]]:
        return [(r.method, r.url.path.removeprefix("/api/v1")) for r in self.requests]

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
    text, or an exception to raise."""

    steps: ClassVar[list[Any]] = []

    async def generate_content_async(self, llm_request: LlmRequest, stream: bool = False) -> AsyncGenerator[LlmResponse, None]:
        step = self.steps.pop(0) if self.steps else "done"
        if isinstance(step, Exception):
            raise step
        if isinstance(step, str):
            parts = [types.Part(text=step)]
        else:
            parts = [types.Part(function_call=types.FunctionCall(name=name, args=args)) for name, args in step]
        yield LlmResponse(content=types.Content(role="model", parts=parts), model_version="gemini-test-001")


async def run_agent(root: Any, message: str = "Start the run.", state: dict[str, Any] | None = None) -> list[Any]:
    from google.adk.runners import InMemoryRunner

    runner = InMemoryRunner(agent=root, app_name="cw-test")
    session = await runner.session_service.create_session(app_name="cw-test", user_id="app", state=state or {})
    events = []
    async for event in runner.run_async(
        user_id="app", session_id=session.id, new_message=types.Content(role="user", parts=[types.Part(text=message)])
    ):
        events.append(event)
    return events
