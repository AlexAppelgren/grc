"""watch-sweeper: The proposer. Sweeps the registered regulator sources, registers changes
and files proposals; it holds no tool that decides one.

The prompt and budgets come from backend/agents/watch-sweeper/v<n>/ at build time (deploy.py); the
tools below are exactly the ones that definition lists, and no other."""

from pathlib import Path
from typing import Any

from cw_agents import tools as t
from cw_agents.run import Definition, RunGuard, build_root

KEY = "watch-sweeper"
TOOLS = [
    t.fetch,
    t.startAgentRun,
    t.listVocabularyRows,
    t.listTerms,
    t.listAuthorities,
    t.listSources,
    t.recordSourceCheck,
    t.getRecordSources,
    t.findSimilar,
    t.createChange,
    t.createProposal,
    t.finishAgentRun,
]


def build(definition_dir: Path, *, model: str, project: str, model_location: str = "eu", llm: Any = None) -> RunGuard:
    definition = Definition.load(definition_dir)
    if definition.key != KEY:
        raise ValueError(f"{definition_dir} holds {definition.key}, not {KEY}")
    return build_root(definition, TOOLS, model=model, project=project, model_location=model_location, llm=llm)
