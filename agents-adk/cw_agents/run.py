"""One run of one agent definition: the prompt and budgets of the definition's version,
the counters a run reports, and the guard that takes the run the app opened, hands it to
the model and closes it as failed whatever happened, unless the agent closed it itself."""

import asyncio
import contextlib
import hashlib
import json
import logging
import time
import uuid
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
    closes_run: bool  # the definition holds finishAgentRun; else the app closes the run from the report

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
            budgets={k: int(v) for k, v in (spec.get("budget_defaults") or {}).items()},
            closes_run="finishAgentRun" in tools,
        )


class BudgetSpent(Exception):
    pass


class BudgetMissing(Exception):
    """The definition sets no limit for something the run counts. Never read as "no limit"."""


# What a run counts, as (the counter, the definition's budget it is held to): model calls,
# and each tool call that spends something. The app holds fetches, changes, proposals and
# re-checks to limits of its own as well; the runner's count stops the run's own model first.
SPENDS = {
    "modelCall": ("modelCalls", "max_model_calls_per_run"),
    "fetch": ("fetches", "max_fetches_per_run"),
    "recordSourceCheck": ("rechecks", "max_rechecks_per_run"),  # a re-check; a sweep is not counted
    "createChange": ("changesRegistered", "max_changes_per_run"),
    "createProposal": ("proposalsSubmitted", "max_proposals_per_run"),
    "proposeInstrument": ("proposalsSubmitted", "max_proposals_per_run"),
    "proposeObligation": ("proposalsSubmitted", "max_proposals_per_run"),
    "approveProposal": ("decisions", "max_decisions_per_run"),
    "rejectProposal": ("decisions", "max_decisions_per_run"),
}


def budgets_needed(tool_names: set[str]) -> set[str]:
    return {budget for what, (_, budget) in SPENDS.items() if what == "modelCall" or what in tool_names}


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

    def spend(self, what: str) -> None:
        """Count one unit of `what` (a key of SPENDS); refuse it once the definition's budget
        is used up. A budget the definition does not set stops the run."""
        stat, budget = SPENDS[what]
        if budget not in self.budgets:
            raise BudgetMissing(f"the definition sets no {budget}; the run stops")
        if self.stats.get(stat, 0) >= self.budgets[budget]:
            raise BudgetSpent(f"{budget} ({self.budgets[budget]}) is used up; finish the run")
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


class RunRefused(Exception):
    """What started the agent is not a run the app handed over. No model saw it."""


# The message the app starts a run with (backend-dotnet, AgentsCore.Instructions): exactly
# these fields. `request` is null or a research request with exactly its own.
_START_FIELDS = frozenset({"runId", "agent", "agentVersion", "trigger", "model", "scope", "request"})
_REQUEST_FIELDS = frozenset({"id", "kind", "sourceId", "url", "topic", "fetchedText", "riskFlags", "scopeItem", "untrusted"})
_TRIGGERS = frozenset({"schedule", "manual", "request"})


def run_of_start(ctx: InvocationContext, definition: Definition, max_chars: int) -> str:
    """The id of the run the app opened, or RunRefused. The app is the scheduler of record:
    it opens every run and starts the agent with one message, a JSON object naming the run,
    this definition and the version the app pinned. Anyone allowed to query the deployed
    agent can send it a message, so anything else is refused here, before a model call:
    other text, other fields, earlier events put into the session, another definition, or
    a version this agent was not built from."""
    parts = (ctx.user_content.parts or []) if ctx.user_content else []
    if len(ctx.session.events) > 1 or len(parts) != 1 or not parts[0].text:
        raise RunRefused("a run starts with one text message from the app and nothing else")
    if len(parts[0].text) > max_chars:
        raise RunRefused(f"the start message is longer than {max_chars} characters (CW_RUN_MESSAGE_MAX_CHARS)")
    try:
        start = json.loads(parts[0].text)
    except json.JSONDecodeError:
        raise RunRefused("the start message is not JSON") from None
    if not isinstance(start, dict) or set(start) != _START_FIELDS:
        raise RunRefused("the start message does not hold exactly the fields the app sends")
    request = start["request"]
    if (
        not all(isinstance(start[name], str) for name in ("runId", "agent", "agentVersion", "trigger", "model"))
        or start["trigger"] not in _TRIGGERS
        or not isinstance(start["scope"], dict)
        or not (request is None or (isinstance(request, dict) and set(request) == _REQUEST_FIELDS))
    ):
        raise RunRefused("a field of the start message is not what the app sends")
    if start["agent"] != definition.key:
        raise RunRefused(f"the start message is not for {definition.key}")
    if start["agentVersion"] != str(definition.version):
        raise RunRefused(f"the app pinned another version; this agent is built from version {definition.version}")
    try:
        return str(uuid.UUID(start["runId"]))
    except ValueError:
        raise RunRefused("runId is not a UUID") from None


class RunGuard(BaseAgent):
    """The deployed root agent. Takes the run the app opened and refuses anything else,
    runs the model agent, and closes the run as failed if the model agent did not close it."""

    model_config = ConfigDict(arbitrary_types_allowed=True)

    definition: Definition
    model_name: str

    async def _run_async_impl(self, ctx: InvocationContext) -> AsyncGenerator[Event, None]:
        settings = Settings.from_env()
        run_id = run_of_start(ctx, self.definition, settings.run_message_max_chars)
        api = machine_api()
        state = RunState(
            run_id=run_id,
            budgets=self.definition.budgets,
            model=self.model_name,
            prompt_hash=self.definition.prompt_hash,
            prompt_template=self.definition.prompt_template,
        )
        RUNS[ctx.invocation_id] = state
        error = ""
        ends_at = time.monotonic() + settings.run_max_seconds
        try:
            async with contextlib.aclosing(self.sub_agents[0].run_async(ctx)) as events:
                while True:
                    # Each step gets what is left of the run's time, so a step that hangs
                    # is cut off too.
                    try:
                        event = await asyncio.wait_for(anext(events), max(0.0, ends_at - time.monotonic()))
                    except StopAsyncIteration:
                        break
                    yield event
        except RunStopped as stopped:
            state.finished = True  # the server closed it; nothing left to close
            log.info("run %s stopped by the server: %s", run_id, stopped)
        except (BudgetSpent, BudgetMissing) as budget:
            error = str(budget)
        except TimeoutError:
            # Also a timeout from inside a step; then the run's own time is not the reason.
            error = "TimeoutError: the agent stopped on an error"
            if time.monotonic() >= ends_at:
                error = f"the run passed its {settings.run_max_seconds:g} seconds (CW_RUN_MAX_SECONDS)"
        except Exception as failure:  # noqa: BLE001 - any failure must still close the run
            error = f"{type(failure).__name__}: the agent stopped on an error"
            # The type only: a message or a trace could carry page or bank text into the logs.
            log.error("run %s failed: %s", run_id, type(failure).__name__)
        finally:
            RUNS.pop(ctx.invocation_id, None)
            if not state.finished and self.definition.closes_run:
                await finish(api, state, "failed", error or "the agent ended without finishing the run")
            elif not state.finished:
                state.report.setdefault("status", "failed")
                state.report.setdefault("error", error or "the agent ended without a report")
        if not self.definition.closes_run:
            # The app closes this run from this last event: the counters,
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
    run_of(callback_context.invocation_id).spend("modelCall")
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
    missing = budgets_needed({tool.__name__ for tool in tools}) - set(definition.budgets)
    if missing:
        # Refused at build time, so a definition without a limit is never deployed.
        raise ValueError(f"{definition.pipeline_version} sets no {', '.join(sorted(missing))} under budget_defaults")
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
