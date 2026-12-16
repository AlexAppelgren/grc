#!/usr/bin/env python
"""Requirements coverage for the SEB edition: an applying scenario with no .NET test, or a
requirement with no applying scenario, fails the build.

backend/scripts/requirements_coverage.py checks the same specs against Django's
tests_scenarios.py and is unchanged. This gate reads the edition marks in the app specs and
the tests of backend-dotnet.

Sources and grammar:

- PRD.md requirement IDs: table rows `| <PREFIX>-<nn> | ... |`, the journey prefix `J-` excluded.
- backend/apps/*/app.md requirement rows. The last column, "SEB edition", holds `kept`,
  `changed (SPEC <section>)`, `removed (SPEC <section>)` or `new (SPEC <section>)`.
- backend/apps/*/app.md scenario headings, in the grammar of the Django gate:
      ### <PREFIX>-S<n> — <Title> `@integration`[ `@e2e`] (<refs>)
  A scenario does not apply when the line directly below its heading reads
      Not in the SEB edition: SPEC <section>.
  A line `SEB edition reads: ...` there says how the scenario reads and changes nothing here.
- backend-dotnet/tests/**/*.cs: the method after `[Fact]` or `[Theory]`. Its name starts with
  the scenario IDs it proves, hyphens written as underscores: `ID_S3_...`, `CAS_S9_and_S10_...`,
  `REG_S5_REG_S6_...`, `REG_S12_to_REG_S15_...` (a range, both ends included).
- frontend/tests/e2e/*.spec.ts: a `test(` or `test.fixme(` whose title, or the title of a
  `test.describe(` around it, carries `@seb`. Its title names the scenario IDs it proves. A
  describe at the start of a line is an outer group; an indented one sits inside the outer group
  and keeps its `@seb`.
- backend-dotnet/requirements-coverage.allow: one ID per line, then " # " and why. It names
  the applying `@integration` scenarios no .NET test carries yet, and the applying
  requirements no applying scenario covers yet. It can only shrink: a line whose scenario
  has a test, or whose requirement has a scenario, fails.

Refused: an applying `@integration` scenario with no .NET test that the allow file does not
name; a stale, unknown, repeated or unexplained allow line; a test or `@seb` journey that names
an ID no app.md defines or a scenario that is not in the edition; a `@seb` journey that names a
scenario without `@e2e`; a requirement with no "SEB edition" value; a requirement that applies
and has no applying scenario; a scenario that applies while every requirement it names is removed.

An applying `@e2e` scenario with no `@seb` journey is counted and does not fail: the journeys
of the Django stack are not ported (docs/seb/SPEC.md section 15).

`python backend-dotnet/scripts/requirements_coverage_seb.py` from anywhere. The parser's own
tests: `python -m unittest discover -s backend-dotnet/scripts -p "test_*.py"`.
"""

from __future__ import annotations

import re
import sys
from dataclasses import dataclass
from pathlib import Path

DOTNET = Path(__file__).resolve().parent.parent
ROOT = DOTNET.parent
ALLOW = DOTNET / "requirements-coverage.allow"

REQ_ID = r"(?!J-)[A-Z0-9]+-\d{2}"
REQ_ROW = re.compile(rf"^\|\s*({REQ_ID})\s*\|.*\|\s*([^|]*?)\s*\|\s*$", re.M)
EDITION = re.compile(r"kept|(?:changed|removed|new) \(SPEC \d+(?:\.\d+)?\)")
HEADING = re.compile(
    r"^###\s+(?P<id>[A-Z0-9]+-S\d+)\s+—\s+.+?\s+(?P<tags>(?:`@\w+`\s*)+)\((?P<refs>[^)]*)\)[ \t]*\n(?P<below>[^\n]*)",
    re.M,
)
NOT_IN_EDITION = re.compile(r"Not in the SEB edition: SPEC \d+(?:\.\d+)?\.")
TEST_ATTRIBUTE = re.compile(r"^\s*\[(?:Fact|Theory)\b")
TEST_METHOD = re.compile(r"^\s*public\s+[\w<>\[\], ?]+\s+(\w+)\s*\(")
NAME_ID = re.compile(r"(?:(?:_and|_to)?_)?(?:([A-Z][A-Z0-9]+)_)?S(\d+)(?=_|$)")
JOURNEY = re.compile(r"\btest(\.describe|\.fixme)?\(\s*(['\"`])(.*?)\2", re.S)
SCENARIO_ID = re.compile(r"\b[A-Z0-9]+-S\d+\b")


@dataclass(frozen=True)
class Scenario:
    id: str
    integration: bool
    e2e: bool
    refs: frozenset[str]
    applies: bool


def prd_requirements(text: str) -> set[str]:
    return {m.group(1) for m in REQ_ROW.finditer(text)}


def parse_app(text: str) -> tuple[dict[str, str], list[Scenario], list[str]]:
    """One app.md: each requirement's "SEB edition" value, its scenarios, and what is malformed."""
    problems: list[str] = []
    editions = {m.group(1): m.group(2) for m in REQ_ROW.finditer(text)}
    for rid, value in editions.items():
        if not EDITION.fullmatch(value):
            problems.append(f'{rid}: the "SEB edition" column holds "{value}", not kept, changed, removed or new with its SPEC section')
    scenarios: list[Scenario] = []
    for m in HEADING.finditer(text):
        below = m.group("below").strip()
        marked = below.startswith("Not in the SEB edition")
        if marked and not NOT_IN_EDITION.fullmatch(below):
            problems.append(f'{m.group("id")}: write the line as "Not in the SEB edition: SPEC <section>."')
        tags = set(re.findall(r"@\w+", m.group("tags")))
        refs = frozenset(r.strip() for r in m.group("refs").split(",") if re.fullmatch(REQ_ID, r.strip()))
        scenarios.append(Scenario(m.group("id"), "@integration" in tags, "@e2e" in tags, refs, not marked))
    return editions, scenarios, problems


def ids_in_test_name(name: str) -> list[str]:
    """The scenario IDs a test method's name starts with: `CAS_S9_and_S10_x` gives CAS-S9 and CAS-S10."""
    ids: list[str] = []
    prefix, at, ranged = None, 0, False
    while m := NAME_ID.match(name, at):
        prefix = m.group(1) or prefix
        if prefix is None:
            break
        number = int(m.group(2))
        first = int(ids[-1].rsplit("S", 1)[1]) + 1 if ranged and ids and ids[-1].startswith(prefix + "-S") else number
        ids.extend(f"{prefix}-S{n}" for n in range(first, number + 1))
        at = m.end()
        ranged = name.startswith("_to_", at)
    return ids


def test_names(text: str) -> list[str]:
    """The names of the methods that follow `[Fact]` or `[Theory]` in one C# file."""
    names: list[str] = []
    waiting = False
    for line in text.splitlines():
        if TEST_ATTRIBUTE.match(line):
            waiting = True
        elif waiting and (m := TEST_METHOD.match(line)):
            names.append(m.group(1))
            waiting = False
    return names


def seb_journey_ids(text: str, runs_only: bool = False) -> set[str]:
    """The scenario IDs in the titles of the `@seb` journeys of one spec file.

    A `test.describe(` at the start of a line opens a new outer group; an indented one is a group
    inside it, which keeps the outer group's `@seb`. With `runs_only`, a `test.fixme(` is left out:
    it names a scenario that no journey runs yet.
    """
    ids: set[str] = set()
    outer = inner = ""
    for m in JOURNEY.finditer(text):
        kind, title = m.group(1), m.group(3)
        if kind == ".describe":
            if m.start() == 0 or text[m.start() - 1] == "\n":
                outer, inner = title, ""
            else:
                inner = title
        elif "@seb" in title or "@seb" in outer or "@seb" in inner:
            if not (runs_only and kind == ".fixme"):
                ids.update(SCENARIO_ID.findall(title))
    return ids


def parse_allow(text: str) -> tuple[list[str], list[str]]:
    """The IDs the allow file names, in order, and its malformed lines."""
    ids: list[str] = []
    problems: list[str] = []
    for line in text.splitlines():
        if not line.strip() or line.lstrip().startswith("#"):
            continue
        entry, _, reason = line.partition(" # ")
        if not re.fullmatch(rf"[A-Z0-9]+-S\d+|{REQ_ID}", entry.strip()) or not reason.strip():
            problems.append(f'requirements-coverage.allow: "{line.strip()}" is not an ID, then " # " and a reason')
        else:
            ids.append(entry.strip())
    return ids, problems


def check(
    requirements: set[str],
    editions: dict[str, str],
    scenarios: list[Scenario],
    tested: dict[str, str],
    journeys: set[str],
    allowed: list[str],
) -> tuple[list[str], str]:
    """Every problem, and the counts for the summary line. `tested` maps a scenario ID to one test that names it."""
    problems: list[str] = []
    by_id = {s.id: s for s in scenarios}
    removed = {rid for rid, value in editions.items() if value.startswith("removed")}

    for rid in sorted(requirements - set(editions)):
        problems.append(f"{rid}: no app.md requirement table lists it")
    for sid, test in sorted(tested.items()):
        if sid not in by_id:
            problems.append(f"{test} names {sid}, which no app.md defines")
        elif not by_id[sid].applies:
            problems.append(f"{test} names {sid}, which is marked as not in the SEB edition")
    for sid in sorted(journeys):
        if sid not in by_id:
            problems.append(f"a @seb journey names {sid}, which no app.md defines")
        elif not by_id[sid].applies:
            problems.append(f"a @seb journey names {sid}, which is marked as not in the SEB edition")
        elif not by_id[sid].e2e:
            problems.append(f"a @seb journey names {sid}, which is not tagged @e2e")

    applying = [s for s in scenarios if s.applies]
    for s in applying:
        if s.refs and s.refs <= removed:
            problems.append(f"{s.id} applies, and every requirement it names is removed")
    covered = {ref for s in applying for ref in s.refs}
    uncovered = {rid for rid in requirements & set(editions) if rid not in removed and rid not in covered}
    untested = {s.id for s in applying if s.integration and s.id not in tested}

    for entry in sorted(set(allowed)):
        if allowed.count(entry) > 1:
            problems.append(f"requirements-coverage.allow names {entry} more than once")
        if entry in untested or entry in uncovered:
            continue
        if entry in tested and entry in by_id and by_id[entry].applies:
            problems.append(f"requirements-coverage.allow names {entry}, which {tested[entry]} now proves: delete the line")
        elif entry in requirements and entry in covered:
            problems.append(f"requirements-coverage.allow names {entry}, which an applying scenario now covers: delete the line")
        else:
            problems.append(f"requirements-coverage.allow names {entry}, which is not an applying @integration scenario or an applying requirement: delete the line")
    for sid in sorted(untested - set(allowed)):
        problems.append(f"{sid}: no .NET test carries it (name one {sid.replace('-', '_')}_...)")
    for rid in sorted(uncovered - set(allowed)):
        problems.append(f"{rid}: it applies and no applying scenario references it")

    integration = [s for s in applying if s.integration]
    e2e = [s for s in applying if s.e2e]
    counts = (
        f"{len(requirements)} requirements ({len(removed)} removed), "
        f"{len(scenarios)} scenarios ({len(scenarios) - len(applying)} not in the edition); "
        f"{len(integration)} applying @integration: {sum(s.id in tested for s in integration)} with a .NET test, "
        f"{len(untested & set(allowed))} allowed, {len(untested - set(allowed))} missing; "
        f"{len(e2e)} applying @e2e: {sum(s.id in journeys for s in e2e)} with a @seb journey"
    )
    return problems, counts


def main() -> int:
    requirements = prd_requirements((ROOT / "PRD.md").read_text(encoding="utf-8"))
    editions: dict[str, str] = {}
    scenarios: list[Scenario] = []
    problems: list[str] = []
    for app_md in sorted((ROOT / "backend" / "apps").glob("*/app.md")):
        app_editions, app_scenarios, app_problems = parse_app(app_md.read_text(encoding="utf-8"))
        editions |= app_editions
        scenarios += app_scenarios
        problems += [f"{app_md.parent.name}/app.md: {p}" for p in app_problems]
    tested: dict[str, str] = {}
    for cs in sorted((DOTNET / "tests").rglob("*.cs")):
        for name in test_names(cs.read_text(encoding="utf-8")):
            for sid in ids_in_test_name(name):
                tested.setdefault(sid, f"{cs.name}: {name}")
    journeys: set[str] = set()
    for spec in sorted((ROOT / "frontend" / "tests" / "e2e").glob("*.spec.ts")):
        journeys |= seb_journey_ids(spec.read_text(encoding="utf-8"))
    allowed, allow_problems = parse_allow(ALLOW.read_text(encoding="utf-8"))
    if not requirements or not scenarios or not tested:
        print("requirements_coverage_seb: found no requirements, no scenarios or no .NET tests; nothing was checked")
        return 1
    found, counts = check(requirements, editions, scenarios, tested, journeys, allowed)
    problems += allow_problems + found
    print(f"requirements_coverage_seb: {counts}; {len(problems)} problem(s)")
    for problem in problems:
        print("  " + problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
