# ADR 0078 — Use cases in the form of Use-Case 3.0 join the requirements into paths to a goal

**Date:** 2026-12-16 · **Status:** accepted (Alex, in chat, 2026-12-16: asked whether the spec standard includes use cases based on Use-Case 3.0, then "Yes, for each step in the usecase also include the reference to each applicable requirement"; D-158)

## Context

The spec standard (playbook Appendix B) holds each app's requirements, acceptance criteria and
Gherkin scenarios, and the PRD's golden-path journeys J-1 to J-13 show a few paths end to
end. Nothing showed every path a person or an agent takes to a goal, which requirement each
step of that path serves, or which part of a path the tests prove. A requirement could be
built and tested and still not be part of any path a user takes, and a reviewer at SEB had
to read 22 requirement groups to see how the product is used.

*Use-Case 3.0: The Guide to Succeeding with Use Cases, Refreshed* (Ivar Jacobson, Ian Spence
and Keith de Mendonca, Ivar Jacobson International, May 2024) describes a light form: a
use-case model of actors and use cases, a narrative of a basic flow and alternative flows,
use-case slices that run through one or more flows and are completed by test cases, and
supporting information for what holds across all use cases. It names states for a use case
(Goal Established to All Flows Fulfilled) and for a slice (Identified to Verified).

## Decision

1. **Where.** The use-case model is `docs/seb/use-cases/README.md`: the system of interest,
   the actor table, the use-case table and the supporting information. Each use case is a
   file `UC-<nn>-<name>.md` in the same folder. The `app.md` files, the PRD and the scenario
   IDs do not change: the use cases add a view and replace no spec.
2. **Steps name requirements.** Each numbered step of every flow ends with the requirement
   IDs it serves in square brackets. Every step names at least one, and a requirement the
   edition removed is refused.
3. **Test cases are the scenarios.** A slice names the Gherkin scenarios that complete it. A
   slice is Verified only when a .NET test or a `@seb` journey proves each of them.
4. **Coverage both ways.** Every applying requirement is served by at least one step, and
   every applying scenario is a test case of at least one slice, unless the supporting
   information lists it with a reason, as the guide allows for what holds across use cases.
5. **A gate.** `backend-dotnet/scripts/use_cases_seb.py` checks the grammar and the rules
   above, with its own tests in `test_use_cases_seb.py`. It runs in `scripts/prepush-seb.sh`
   and in the workflow "SEB edition", together with the gate scripts' own tests, which ran
   nowhere before. A change to a requirement or a scenario changes the use cases in the same
   commit.
6. **Narrative level.** The edition writes Essential Outline, the guide's level that says for
   each step whether the actor or the system acts.

## Consequences

- A reviewer reads 20 use cases to see how Compliance Watch is used and follows each step to
  its requirement and each slice to its tests.
- The use-case and slice states show progress that the requirement statuses do not show: a
  use case is fulfilled only when the slices through its flows are proven.
- The use cases must follow every change of a requirement or a scenario; the gate refuses a
  reference that no longer exists and coverage that is lost.
- The use-case realization of the guide (how the system's parts carry out a use case) is not
  written: `docs/seb/ARCHITECTURE.md` and the code hold that view.
- CLAUDE.md's rule "Never invent another spec format" holds: this is the owner's decision,
  recorded here, and the use cases cite the existing spec IDs rather than restate them.
