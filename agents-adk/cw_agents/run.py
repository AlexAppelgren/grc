"""One run of one agent definition: the prompt and budgets of the definition's version,
the counters a run reports, and the guard that opens the run, hands it to the model and
closes it as failed whatever happened, unless the agent closed it itself."""

import hashlib
import json
import logging
from collections.abc import AsyncGenerator
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

from google.adk.agents import BaseAgent, LlmAgent
from google.adk.agents.callback_context import CallbackContext
from google.adk.agents.invocation_context import InvocationContext
from google.adk.events import Event
from google.adk.models import Gemini, LlmRequest, LlmResponse
from google.genai import types
from pydantic import ConfigDict

from .api import MachineApi, RunStopped
from .settings import Settings

log = logging.getLogger("cw_agents")


@dataclass(frozen=True)
class Definition:
    """What deploy.py reads from backend/agents/<key>/v<n>/ at build time; it travels with
    the deployed agent, so the runtime never reads the repository."""

    key: str
    version: int
    prompt: str
    budgets: dict[str, int]
    opens_run: bool  # the definition holds startAgentRun and finishAgentRun

    @property
    def pipeline_version(self) -> str:
        return f"{self.key}-v{self.version}"

    @property
    def prompt_template(self) -> str:
        return f"{self.key}/v{self.version}/prompt.md"

    @property
    def prompt_hash(self) -> str:
        return hashlib.sha256(self.prompt.encode()).hexdigest()

    @classmethod
    def load(cls, folder: Path) -> "Definition":
        import yaml

        spec = yaml.safe_load((folder / "definition.yaml").read_text(encoding="utf-8"))
        text = (folder / spec["prompt"]).read_text(encoding="utf-8")
        # The prompt file opens with a status header for people; the model reads what
        # follows the first rule.
        prompt = text.split("\n---\n", 1)[1].strip() if "\n---\n" in text else text
        tools = {t["name"] for t in spec["tools"]}
        return cls(
            key=spec["id"],
            version=int(spec["version"]),
            prompt=prompt,
            budgets={k: int(v) for k, v in spec["budget_defaults"].items()},
            opens_run={"startAgentRun", "finishAgentRun"} <= tools,
        )


class BudgetSpent(Exception):
    pass


@dataclass
class RunState:
    run_id: str
    budgets: dict[str, int]
    model: str
    prompt_hash: str
    prompt_template: str
    stats: dict[str, int] = field(default_factory=dict)
    model_version: str = ""
    finished: bool = False
    report: dict[str, Any] = field(default_factory=dict)  # scope-researcher: what the app reads back

    def spend(self, stat: str, budget: str) -> None:
        """Count one unit; refuse it once the definition's budget is used up."""
        limit = self.budgets.get(budget)
        if limit is not None and self.stats.get(stat, 0) >= limit:
            raise BudgetSpent(f"{budget} ({limit}) is used up; finish the run")
        self.stats[stat] = self.stats.get(stat, 0) + 1


_API: list[MachineApi] = []


def machine_api() -> MachineApi:
    """One client per process, built on the runtime from its environment, never pickled."""
    if not _API:
        _API.append(MachineApi(Settings.from_env()))
    return _API[0]


def use_api(api: MachineApi) -> None:
    """Tests hand in a client on a mock transport."""
    _API[:] = [api]


# Live runs by invocation id. A deployed agent can serve several queries at once.
RUNS: dict[str, RunState] = {}


def run_of(invocation_id: str) -> RunState:
    return RUNS[invocation_id]


def _run_id_from_message(ctx: InvocationContext) -> str:
    """The app may pass the run it opened as {"runId": ...} in the message text."""
    content = ctx.user_content
    for part in (content.parts or []) if content else []:
        try:
            value = json.loads(part.text or "")
        except json.JSONDecodeError:
            continue
        if isinstance(value, dict) and isinstance(value.get("runId"), str):
            return value["runId"]
    return ""


class RunGuard(BaseAgent):
    """The deployed root agent. Opens the run (or takes the one the app opened), runs the
    model agent, and closes the run as failed if the model agent did not close it."""

    model_config = ConfigDict(arbitrary_types_allowed=True)

    definition: Definition
    model_name: str

    async def _run_async_impl(self, ctx: InvocationContext) -> AsyncGenerator[Event, None]:
        api = machine_api()
        run_id = str(ctx.session.state.get("run_id") or _run_id_from_message(ctx))
        if not run_id:
            if not self.definition.opens_run:
                raise RuntimeError(f"{self.definition.key} runs are opened by the app, never by the agent")
            opened = await api.call(
                "POST",
                "/agent-runs",
                body={
                    "agent": self.definition.key,
                    "model": self.model_name,
                    "pipelineVersion": self.definition.pipeline_version,
                },
            )
            run_id = str(opened["id"])
        state = RunState(
            run_id=run_id,
            budgets=self.definition.budgets,
            model=self.model_name,
            prompt_hash=self.definition.prompt_hash,
            prompt_template=self.definition.prompt_template,
        )
        RUNS[ctx.invocation_id] = state
        error = ""
        try:
            async for event in self.sub_agents[0].run_async(ctx):
                yield event
        except RunStopped as stopped:
            state.finished = True  # the server closed it; nothing left to close
            log.info("run %s stopped by the server: %s", run_id, stopped)
        except BudgetSpent as spent:
            error = str(spent)
        except Exception as failure:  # noqa: BLE001 - any failure must still close the run
            error = f"{type(failure).__name__}: the agent stopped on an error"
            # The type only: a message or a trace could carry page or bank text into the logs.
            log.error("run %s failed: %s", run_id, type(failure).__name__)
        finally:
            RUNS.pop(ctx.invocation_id, None)
            if not state.finished and self.definition.opens_run:
                await finish(api, state, "failed", error or "the agent ended without finishing the run")
            elif not state.finished:
                state.report.setdefault("status", "failed")
                state.report.setdefault("error", error or "the agent ended without a report")
        if not self.definition.opens_run:
            # The app opened this run and closes it from this last event: the counters,
            # how it ended and the proposal events it validates and files (AGT-06).
            report = {"runId": run_id, **state.report, "counters": {**state.report.get("counters", {}), **state.stats}}
            yield Event(
                author=self.name,
                invocation_id=ctx.invocation_id,
                content=types.Content(role="model", parts=[types.Part(text=json.dumps({"cwRunReport": report}))]),
            )


async def finish(api: MachineApi, state: RunState, status: str, error: str | None, stats: dict[str, int] | None = None) -> Any:
    """PATCH /agent-runs/{id}. modelCalls and fetches are the guard's own counts: the model
    reports the rest, and cannot lower what the guard counted."""
    merged = {**(stats or {}), **{k: state.stats.get(k, 0) for k in ("modelCalls", "fetches")}}
    for k in ("changesRegistered", "proposalsSubmitted"):
        if k in state.stats:
            merged[k] = max(merged.get(k, 0), state.stats[k])
    try:
        result = await api.call(
            "PATCH",
            f"/agent-runs/{state.run_id}",
            body={"status": status, "stats": merged, "error": (error or None) and error[:2000]},
        )
    except RunStopped:
        result = None
    state.finished = True
    return result


def count_model_call(callback_context: CallbackContext, llm_request: LlmRequest) -> LlmResponse | None:
    """Every model call is counted against the definition's budget before it is made."""
    run_of(callback_context.invocation_id).spend("modelCalls", "max_model_calls_per_run")
    return None


def keep_model_version(callback_context: CallbackContext, llm_response: LlmResponse) -> LlmResponse | None:
    if llm_response.model_version:
        run_of(callback_context.invocation_id).model_version = llm_response.model_version
    return None


def eu_gemini(model: str, project: str, location: str) -> Gemini:
    """Gemini on Vertex AI at the EU multi-region endpoint, aiplatform.eu.rep.googleapis.com,
    whatever region the agent itself runs in."""
    return Gemini(model=model, client_kwargs={"enterprise": True, "project": project, "location": location})


def build_root(
    definition: Definition,
    tools: list[Any],
    *,
    model: str,
    project: str,
    model_location: str,
    llm: Any = None,
) -> RunGuard:
    worker = LlmAgent(
        name=definition.key.replace("-", "_") + "_model",
        model=llm or eu_gemini(model, project, model_location),
        static_instruction=definition.prompt,
        tools=tools,
        before_model_callback=count_model_call,
        after_model_callback=keep_model_version,
    )
    return RunGuard(
        name=definition.key.replace("-", "_"),
        description=f"Compliance Watch {definition.key} v{definition.version}",
        sub_agents=[worker],
        definition=definition,
        model_name=model,
    )


def in_memory_sessions() -> Any:
    """Sessions live in the agent's memory for one query and are gone when it ends. A run's
    record is the app's agent_run row and audit trail; nothing a run read (pages, a bank's
    own text) is kept by the platform's managed session store."""
    from google.adk.sessions import InMemorySessionService

    return InMemorySessionService()
