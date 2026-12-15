"""scope-researcher: Researches an approved scope item from its public addresses and reports
proposals as runner events the app validates and files. It calls no write operation.

The prompt and budgets come from backend/agents/scope-researcher/v<n>/ at build time (deploy.py); the
tools below are exactly the ones that definition lists, and no other."""

from pathlib import Path
from typing import Any

from cw_agents import tools as t
from cw_agents.run import Definition, RunGuard, build_root

KEY = "scope-researcher"
TOOLS = [
    t.fetch,
    t.listVocabularyRows,
    t.listTerms,
    t.listAuthorities,
    t.findSimilar,
    t.proposeInstrument,
    t.proposeObligation,
    t.report,
]


def build(definition_dir: Path, *, model: str, project: str, model_location: str = "eu", llm: Any = None) -> RunGuard:
    definition = Definition.load(definition_dir)
    if definition.key != KEY:
        raise ValueError(f"{definition_dir} holds {definition.key}, not {KEY}")
    return build_root(definition, TOOLS, model=model, project=project, model_location=model_location, llm=llm)
