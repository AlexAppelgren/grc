#!/usr/bin/env python
"""The use-case gate of the SEB edition (Use-Case 3.0, ADR 0078).

The use cases live in docs/seb/use-cases/: README.md holds the use-case model (the actors,
the use cases and the supporting information) and each UC-<nn>-<name>.md holds one use case's
narrative and slices. The requirements and scenarios they name live in backend/apps/*/app.md;
this gate reads both and refuses a use case that names something that does not exist or does
not apply, and an applying requirement or scenario that no use case and no line of the
supporting information covers.

Grammar of a use case file (docs/seb/use-cases/README.md says it in words):

    # UC-06 — Triage a regulatory change
    | Primary actor | Compliance officer |
    | Supporting actors | Research agent, Gemini |        ("none" when there is none)
    | Goal | ... |
    | State | Sufficient Flows Fulfilled |
    | Narrative level | Essential Outline |
    ## Basic flow
    The use case starts when ...
    1. A step, then the requirements it serves. [WAT-01, CAS-01]
    The use case ends when ...
    ## Alternative flows
    ### A1 — A name (at step 3)
    1. A step. [CAS-02]
    The flow rejoins at step 3.                             (or: The use case ends.)
    ## Slices
    | Slice | Flows | Test cases | State |
    | UC-06.1 A name | Basic, A1 | WAT-S1, CAS-S2 | Verified |

Refused: a file or heading whose ID does not match, or a use case the model does not list; an
actor the model does not name; a state or a narrative level the guide does not define; a basic
flow without its start or end sentence; steps not numbered 1, 2, 3 and on; a step without at
least one requirement in square brackets; a requirement no app.md defines or one the edition
removed; an alternative flow that branches from or rejoins at a step the basic flow does not
have, or that neither rejoins nor ends; a slice that names a flow the use case does not have, no
test case, a scenario no app.md defines or one not in the edition; a slice marked Verified with a
test case no .NET test and no running `@seb` journey proves (a `test.fixme` proves nothing); a use case at Basic Flow Enabled or later
with no Implemented or Verified slice through its basic flow, or at All Flows Fulfilled with a
flow no Verified slice runs through; an applying requirement no step names and the supporting
information does not list; an applying scenario no slice names and the supporting information
does not list; a line of the supporting information that names an ID a use case already covers,
an unknown ID, or no reason.

`python backend-dotnet/scripts/use_cases_seb.py` from anywhere. Its own tests:
`python -m unittest discover -s backend-dotnet/scripts -p "test_*.py"`.
"""

from __future__ import annotations

import re
import sys
from dataclasses import dataclass, field
from pathlib import Path

import requirements_coverage_seb as coverage

USE_CASES = coverage.ROOT / "docs" / "seb" / "use-cases"

UC_STATES = ["Goal Established", "Flow Structure Understood", "Basic Flow Enabled", "Sufficient Flows Fulfilled", "All Flows Fulfilled"]
SLICE_STATES = ["Identified", "Defined", "Analyzed", "Prepared", "Implemented", "Verified"]
NARRATIVE_LEVELS = ["Briefly Described", "Bulleted Outline", "Essential Outline", "Fully Described"]

UC_FILE = re.compile(r"UC-(\d{2})-[a-z0-9-]+\.md")
TITLE = re.compile(r"^# (UC-\d{2}) — (.+?)\s*$", re.M)
FIELD = re.compile(r"^\|\s*(Primary actor|Supporting actors|Goal|State|Narrative level)\s*\|\s*(.*?)\s*\|\s*$", re.M)
SECTION = re.compile(r"^## (.+?)\s*$", re.M)
ALT = re.compile(r"^### (A\d+) — (.+?) \(at step (\d+)\)\s*$", re.M)
STEP = re.compile(r"^(\d+)\. (.+)$", re.M)
REFS = re.compile(r"\[([^\]]+)\]\s*$")
REJOIN = re.compile(r"^The flow rejoins at step (\d+)\.\s*$", re.M)
ENDS = re.compile(r"^The use case ends\.\s*$", re.M)
SLICE_ROW = re.compile(r"^\|\s*(UC-\d{2}\.\d+) (.+?)\s*\|\s*(.*?)\s*\|\s*(.*?)\s*\|\s*(.*?)\s*\|\s*$", re.M)
MODEL_ROW = re.compile(r"^\|\s*\[?(UC-\d{2})\]?(?:\([^)]*\))?\s*\|\s*(.+?)\s*\|", re.M)
ACTOR_ROW = re.compile(r"^\|\s*([^|]+?)\s*\|\s*(Primary|Supporting)\s*\|", re.M)
GLOBAL_ROW = re.compile(rf"^\|\s*({coverage.REQ_ID}|[A-Z0-9]+-S\d+)\s*\|\s*(.*?)\s*\|\s*$", re.M)


@dataclass
class Flow:
    name: str
    steps: list[tuple[int, list[str]]] = field(default_factory=list)
    at: int | None = None
    rejoins: int | None = None
    ends: bool = False


@dataclass
class Slice:
    id: str
    flows: list[str]
    tests: list[str]
    state: str


@dataclass
class UseCase:
    id: str
    name: str
    fields: dict[str, str]
    flows: dict[str, Flow]
    slices: list[Slice]


def sections(text: str) -> dict[str, str]:
    """The text under each `## ` heading."""
    found = list(SECTION.finditer(text))
    return {m.group(1): text[m.end() : found[i + 1].start() if i + 1 < len(found) else len(text)] for i, m in enumerate(found)}


def steps_of(text: str, where: str, problems: list[str]) -> list[tuple[int, list[str]]]:
    steps: list[tuple[int, list[str]]] = []
    for m in STEP.finditer(text):
        number, body = int(m.group(1)), m.group(2)
        if number != len(steps) + 1:
            problems.append(f"{where}: step {number} follows step {len(steps)}; number the steps 1, 2, 3 and on")
        refs = REFS.search(body)
        ids = [r.strip() for r in refs.group(1).split(",")] if refs else []
        if not ids:
            problems.append(f"{where}, step {number}: name the requirements it serves in square brackets at its end")
        steps.append((number, ids))
    return steps


def parse_use_case(name: str, text: str) -> tuple[UseCase | None, list[str]]:
    problems: list[str] = []
    file_match = UC_FILE.fullmatch(name)
    title = TITLE.search(text)
    if not file_match or not title:
        return None, [f"{name}: name the file UC-<nn>-<name>.md and start it with '# UC-<nn> — <name>'"]
    uc_id = title.group(1)
    if uc_id != f"UC-{file_match.group(1)}":
        problems.append(f"{name}: the heading names {uc_id}")
    fields = {m.group(1): m.group(2) for m in FIELD.finditer(text)}
    for key in ["Primary actor", "Supporting actors", "Goal", "State", "Narrative level"]:
        if not fields.get(key):
            problems.append(f"{uc_id}: the header table has no '{key}'")
    if fields.get("State") and fields["State"] not in UC_STATES:
        problems.append(f"{uc_id}: state '{fields['State']}' is not one of {', '.join(UC_STATES)}")
    if fields.get("Narrative level") and fields["Narrative level"] not in NARRATIVE_LEVELS:
        problems.append(f"{uc_id}: narrative level '{fields['Narrative level']}' is not one of {', '.join(NARRATIVE_LEVELS)}")

    parts = sections(text)
    flows: dict[str, Flow] = {}
    basic_text = parts.get("Basic flow", "")
    if not basic_text:
        problems.append(f"{uc_id}: there is no '## Basic flow'")
    else:
        if not re.search(r"^The use case starts when ", basic_text, re.M):
            problems.append(f"{uc_id}: the basic flow does not open with 'The use case starts when ...'")
        if not re.search(r"^The use case ends", basic_text, re.M):
            problems.append(f"{uc_id}: the basic flow does not close with 'The use case ends ...'")
        flows["Basic"] = Flow("Basic", steps_of(basic_text, f"{uc_id} basic flow", problems))
        if not flows["Basic"].steps:
            problems.append(f"{uc_id}: the basic flow has no numbered step")
    alt_text = parts.get("Alternative flows", "")
    alts = list(ALT.finditer(alt_text))
    for i, m in enumerate(alts):
        body = alt_text[m.end() : alts[i + 1].start() if i + 1 < len(alts) else len(alt_text)]
        where = f"{uc_id} {m.group(1)}"
        flow = Flow(m.group(1), steps_of(body, where, problems), at=int(m.group(3)))
        rejoin = REJOIN.search(body)
        flow.rejoins = int(rejoin.group(1)) if rejoin else None
        flow.ends = bool(ENDS.search(body))
        if flow.name in flows:
            problems.append(f"{where}: the name is used twice")
        if not flow.steps:
            problems.append(f"{where}: the flow has no numbered step")
        if flow.rejoins is None and not flow.ends:
            problems.append(f"{where}: close the flow with 'The flow rejoins at step <n>.' or 'The use case ends.'")
        flows[flow.name] = flow
    if len(alts) != len(re.findall(r"^### ", alt_text, re.M)):
        problems.append(f"{uc_id}: write each alternative flow's heading as '### A<n> — <name> (at step <n>)'")
    basic_steps = {n for n, _ in flows["Basic"].steps} if "Basic" in flows else set()
    for flow in flows.values():
        for point, what in ((flow.at, "branches from"), (flow.rejoins, "rejoins at")):
            if point is not None and point not in basic_steps:
                problems.append(f"{uc_id} {flow.name}: it {what} step {point}, which the basic flow does not have")

    slices: list[Slice] = []
    for m in SLICE_ROW.finditer(parts.get("Slices", "")):
        flow_names = [f.strip() for f in m.group(3).split(",") if f.strip()]
        tests = [t.strip() for t in m.group(4).split(",") if t.strip()]
        slices.append(Slice(m.group(1), flow_names, tests, m.group(5)))
        if not m.group(1).startswith(uc_id + "."):
            problems.append(f"{uc_id}: slice {m.group(1)} carries another use case's number")
        for f in flow_names:
            if f not in flows:
                problems.append(f"{m.group(1)}: it names flow '{f}', which {uc_id} does not have")
        if not tests:
            problems.append(f"{m.group(1)}: a slice is completed by its test cases; it names none")
        if m.group(5) not in SLICE_STATES:
            problems.append(f"{m.group(1)}: state '{m.group(5)}' is not one of {', '.join(SLICE_STATES)}")
    if not slices:
        problems.append(f"{uc_id}: there is no slice under '## Slices'")
    return UseCase(uc_id, title.group(2), fields, flows, slices), problems


def parse_model(text: str) -> tuple[dict[str, str], set[str], dict[str, str], list[str]]:
    """README.md: the use cases it lists, the actors it names, and the supporting information's IDs with their reasons."""
    parts = sections(text)
    listed = {m.group(1): m.group(2) for m in MODEL_ROW.finditer(parts.get("Use cases", ""))}
    actors = {m.group(1) for m in ACTOR_ROW.finditer(parts.get("Actors", ""))}
    global_ids: dict[str, str] = {}
    problems: list[str] = []
    for m in GLOBAL_ROW.finditer(parts.get("Supporting information", "")):
        if m.group(1) in global_ids:
            problems.append(f"README.md: the supporting information lists {m.group(1)} twice")
        if not m.group(2):
            problems.append(f"README.md: the supporting information lists {m.group(1)} with no reason")
        global_ids[m.group(1)] = m.group(2)
    return listed, actors, global_ids, problems


def check(
    use_cases: list[UseCase],
    listed: dict[str, str],
    actors: set[str],
    global_ids: dict[str, str],
    editions: dict[str, str],
    scenarios: list[coverage.Scenario],
    proven: set[str],
) -> tuple[list[str], str]:
    problems: list[str] = []
    applying_req = {r for r, e in editions.items() if not e.startswith("removed")}
    by_id = {s.id: s for s in scenarios}
    applying_scn = {s.id for s in scenarios if s.applies}
    named_reqs: set[str] = set()
    named_scns: set[str] = set()
    seen: set[str] = set()
    for uc in use_cases:
        if uc.id in seen:
            problems.append(f"{uc.id}: two files carry this ID")
        seen.add(uc.id)
        if uc.id not in listed:
            problems.append(f"{uc.id}: the use-case model in README.md does not list it")
        elif listed[uc.id] != uc.name:
            problems.append(f"{uc.id}: README.md names it '{listed[uc.id]}', its file '{uc.name}'")
        names = [uc.fields.get("Primary actor", "")] + [
            a.strip() for a in uc.fields.get("Supporting actors", "").split(",") if a.strip() and a.strip() != "none"
        ]
        for actor in names:
            if actor and actor not in actors:
                problems.append(f"{uc.id}: actor '{actor}' is not in the model's actor table")
        for flow in uc.flows.values():
            for number, ids in flow.steps:
                for rid in ids:
                    if rid not in editions:
                        problems.append(f"{uc.id} {flow.name}, step {number}: {rid} is no requirement of an app.md")
                    elif rid not in applying_req:
                        problems.append(f"{uc.id} {flow.name}, step {number}: {rid} is removed in the SEB edition")
                    named_reqs.add(rid)
        for sl in uc.slices:
            for sid in sl.tests:
                if sid not in by_id:
                    problems.append(f"{sl.id}: test case {sid} is no scenario of an app.md")
                elif sid not in applying_scn:
                    problems.append(f"{sl.id}: test case {sid} is not in the SEB edition")
                elif sl.state == "Verified" and sid not in proven:
                    problems.append(f"{sl.id}: marked Verified, but no .NET test and no @seb journey proves {sid}")
                named_scns.add(sid)
        state = uc.fields.get("State", "")
        if state in UC_STATES:
            rank = UC_STATES.index(state)
            if rank >= UC_STATES.index("Basic Flow Enabled") and not any(
                "Basic" in s.flows and s.state in ("Implemented", "Verified") for s in uc.slices
            ):
                problems.append(f"{uc.id}: state {state} needs an Implemented or Verified slice through the basic flow")
            if state == "All Flows Fulfilled":
                for name in uc.flows:
                    if not any(name in s.flows and s.state == "Verified" for s in uc.slices):
                        problems.append(f"{uc.id}: state All Flows Fulfilled, but no Verified slice runs through {name}")
    for uc_id in listed:
        if uc_id not in seen:
            problems.append(f"{uc_id}: README.md lists it and no file holds it")
    for gid in global_ids:
        if gid not in editions and gid not in by_id:
            problems.append(f"README.md: the supporting information lists {gid}, which no app.md defines")
        elif gid in named_reqs or gid in named_scns:
            problems.append(f"README.md: the supporting information lists {gid}, which a use case already covers")
        elif gid not in applying_req and gid not in applying_scn:
            problems.append(f"README.md: the supporting information lists {gid}, which is not in the SEB edition")
    for rid in sorted(applying_req - named_reqs - set(global_ids)):
        problems.append(f"{rid}: no step of a use case serves it and the supporting information does not list it")
    for sid in sorted(applying_scn - named_scns - set(global_ids), key=lambda s: (s.split("-S")[0], int(s.split("-S")[1]))):
        problems.append(f"{sid}: no slice names it as a test case and the supporting information does not list it")
    steps = sum(len(f.steps) for uc in use_cases for f in uc.flows.values())
    slices = [s for uc in use_cases for s in uc.slices]
    counts = (
        f"{len(use_cases)} use cases, {steps} steps, {len(slices)} slices ({sum(s.state == 'Verified' for s in slices)} Verified); "
        f"{len(applying_req & named_reqs)} of {len(applying_req)} applying requirements served by a step; "
        f"{len(applying_scn & named_scns)} of {len(applying_scn)} applying scenarios in a slice"
    )
    return problems, counts


def main() -> int:
    editions: dict[str, str] = {}
    scenarios: list[coverage.Scenario] = []
    for app_md in sorted((coverage.ROOT / "backend" / "apps").glob("*/app.md")):
        app_editions, app_scenarios, _ = coverage.parse_app(app_md.read_text(encoding="utf-8"))
        editions |= app_editions
        scenarios += app_scenarios
    proven: set[str] = set()
    for cs in sorted((coverage.DOTNET / "tests").rglob("*.cs")):
        for name in coverage.test_names(cs.read_text(encoding="utf-8")):
            proven.update(coverage.ids_in_test_name(name))
    for spec in sorted((coverage.ROOT / "frontend" / "tests" / "e2e").glob("*.spec.ts")):
        proven |= coverage.seb_journey_ids(spec.read_text(encoding="utf-8"), runs_only=True)
    readme = USE_CASES / "README.md"
    if not readme.exists() or not editions:
        print("use_cases_seb: found no use-case model or no requirements; nothing was checked")
        return 1
    listed, actors, global_ids, problems = parse_model(readme.read_text(encoding="utf-8"))
    use_cases: list[UseCase] = []
    for path in sorted(USE_CASES.glob("UC-*.md")):
        uc, found = parse_use_case(path.name, path.read_text(encoding="utf-8"))
        problems += found
        if uc:
            use_cases.append(uc)
    found, counts = check(use_cases, listed, actors, global_ids, editions, scenarios, proven)
    problems += found
    print(f"use_cases_seb: {counts}; {len(problems)} problem(s)")
    for problem in problems:
        print("  " + problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
