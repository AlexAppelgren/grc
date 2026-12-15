---
name: seb-spec
description: Keep the specifications of the SEB edition true and in the standard format (app.md files, docs/seb/SPEC.md, scenario IDs, the requirements coverage gate). Use it when a requirement, a scenario or a behaviour changes, or when a module gets its tests.
---

# Specs of the SEB edition

Precedence: `PRD.md`, then `docs/seb/SPEC.md` for this edition where it amends the PRD, then `docs/DECISIONS.md` and `docs/adr/`.

## Where things live

- A requirement and its scenarios live in `backend/apps/<app>/app.md`, in the four sections of `docs/PLAYBOOK.md` Appendix B. There is no other spec format.
- The requirements table has a Status column for the Django build and an "SEB edition" column: `kept`, `changed (SPEC <section>)` or `removed (SPEC <section>)`.
- A scenario that the edition removed keeps its heading and carries the line `Not in the SEB edition: SPEC <section>.` below it.
- A scenario whose wording names a passkey, an API key or another bank carries the line `SEB edition reads: ...` below its heading.
- `docs/seb/SPEC.md` says what the edition changes and why. It does not hold scenarios.

## When behaviour changes

1. Change the app.md first: the requirement row, the acceptance criterion, the scenario. A new scenario takes the next free number of its prefix. An ID never changes and is never reused.
2. Write the .NET test with the scenario ID at the start of its name (`ID_S42_...`). A journey carries the ID in its title and the tag `@seb`.
3. Run the gate: `python3 backend-dotnet/scripts/requirements_coverage_seb.py`. It fails on an applying `@integration` scenario with no .NET test unless `backend-dotnet/requirements-coverage.allow` names it, and it fails when that file names a scenario that now has a test. The file only shrinks.
4. If the change contradicts a sentence of `docs/seb/SPEC.md`, `docs/seb/ARCHITECTURE.md` or an ADR, correct that sentence in the same commit. A decision gets a D-row in `docs/DECISIONS.md` and, when it is architectural, an ADR.
5. Something that needs a person goes to `docs/TODO_FOR_alex.md`.

Write specs in plain English with short sentences, the active voice and one meaning for each word. A spec never claims what the code does not do.
