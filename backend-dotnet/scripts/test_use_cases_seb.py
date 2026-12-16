"""Tests of the SEB use-case gate's parser and rules.

`python -m unittest discover -s backend-dotnet/scripts -p "test_*.py"`
"""

from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import requirements_coverage_seb as coverage  # noqa: E402
import use_cases_seb as gate  # noqa: E402

MODEL = """
## Actors

| Actor | Kind | Who or what |
|---|---|---|
| Member | Primary | Anyone |
| Mail relay | Supporting | Carries notices |

## Use cases

| Use case | Name | Primary actor | Goal |
|---|---|---|---|
| [UC-20](UC-20-send-feedback.md) | Send feedback | Member | Be heard |

## Supporting information

| ID | Why it is here |
|---|---|
| NFR-02 | Every use case keeps the budgets |
"""

USE_CASE = """# UC-20 — Send feedback

| | |
|---|---|
| Primary actor | Member |
| Supporting actors | Mail relay |
| Goal | Be heard |
| State | Basic Flow Enabled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a member opens the dialog.

1. The member writes the feedback. [FBK-01]
2. The system stores it. [FBK-01, FBK-04]

The use case ends when the feedback is stored.

## Alternative flows

### A1 — Title refused (at step 2)

1. The system refuses an empty title. [FBK-01]

The flow rejoins at step 1.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-20.1 Send it | Basic | FBK-S1 | Verified |
| UC-20.2 Refused | Basic, A1 | FBK-S4 | Implemented |
"""

EDITIONS = {"FBK-01": "new (SPEC 9)", "FBK-04": "new (SPEC 9)", "NFR-02": "kept", "ID-05": "removed (SPEC 4.3)"}
SCENARIOS = [
    coverage.Scenario("FBK-S1", True, True, frozenset({"FBK-01"}), True),
    coverage.Scenario("FBK-S4", True, False, frozenset({"FBK-01"}), True),
    coverage.Scenario("ID-S1", True, False, frozenset({"ID-05"}), False),
]


def run(text: str = USE_CASE, proven: frozenset[str] = frozenset({"FBK-S1"}), model: str = MODEL) -> list[str]:
    uc, problems = gate.parse_use_case("UC-20-send-feedback.md", text)
    listed, actors, global_ids, model_problems = gate.parse_model(model)
    found, _ = gate.check([uc] if uc else [], listed, actors, global_ids, EDITIONS, SCENARIOS, set(proven))
    return problems + model_problems + found


class UseCaseGate(unittest.TestCase):
    def test_a_well_formed_use_case_has_no_problem(self) -> None:
        self.assertEqual(run(), [])

    def test_a_step_without_a_requirement_is_refused(self) -> None:
        problems = run(USE_CASE.replace("1. The member writes the feedback. [FBK-01]", "1. The member writes the feedback."))
        self.assertIn("UC-20 basic flow, step 1: name the requirements it serves in square brackets at its end", problems)

    def test_an_unknown_or_removed_requirement_is_refused(self) -> None:
        problems = run(USE_CASE.replace("[FBK-01, FBK-04]", "[FBK-09, ID-05]"))
        self.assertIn("UC-20 Basic, step 2: FBK-09 is no requirement of an app.md", problems)
        self.assertIn("UC-20 Basic, step 2: ID-05 is removed in the SEB edition", problems)

    def test_steps_are_numbered_in_order(self) -> None:
        problems = run(USE_CASE.replace("2. The system stores it.", "3. The system stores it."))
        self.assertIn("UC-20 basic flow: step 3 follows step 1; number the steps 1, 2, 3 and on", problems)

    def test_an_alternative_flow_branches_and_rejoins_at_basic_steps(self) -> None:
        problems = run(USE_CASE.replace("(at step 2)", "(at step 7)").replace("rejoins at step 1.", "rejoins at step 9."))
        self.assertIn("UC-20 A1: it branches from step 7, which the basic flow does not have", problems)
        self.assertIn("UC-20 A1: it rejoins at step 9, which the basic flow does not have", problems)

    def test_an_alternative_flow_must_rejoin_or_end(self) -> None:
        problems = run(USE_CASE.replace("The flow rejoins at step 1.", ""))
        self.assertIn("UC-20 A1: close the flow with 'The flow rejoins at step <n>.' or 'The use case ends.'", problems)

    def test_a_verified_slice_needs_a_proof_for_each_test_case(self) -> None:
        problems = run(proven=frozenset())
        self.assertIn("UC-20.1: marked Verified, but no .NET test and no @seb journey proves FBK-S1", problems)

    def test_a_slice_names_existing_flows_and_applying_test_cases(self) -> None:
        problems = run(USE_CASE.replace("| Basic, A1 | FBK-S4 |", "| Basic, A2 | ID-S1 |"))
        self.assertIn("UC-20.2: it names flow 'A2', which UC-20 does not have", problems)
        self.assertIn("UC-20.2: test case ID-S1 is not in the SEB edition", problems)

    def test_a_state_needs_its_slices(self) -> None:
        problems = run(USE_CASE.replace("Basic Flow Enabled", "All Flows Fulfilled"))
        self.assertIn("UC-20: state All Flows Fulfilled, but no Verified slice runs through A1", problems)
        problems = run(USE_CASE.replace("| Verified |", "| Defined |").replace("| Implemented |", "| Defined |"))
        self.assertIn("UC-20: state Basic Flow Enabled needs an Implemented or Verified slice through the basic flow", problems)

    def test_an_actor_must_be_in_the_model(self) -> None:
        problems = run(USE_CASE.replace("| Mail relay |", "| Postman |"))
        self.assertIn("UC-20: actor 'Postman' is not in the model's actor table", problems)

    def test_what_no_use_case_covers_is_reported(self) -> None:
        problems = run(model=MODEL.replace("| NFR-02 | Every use case keeps the budgets |", ""))
        self.assertIn("NFR-02: no step of a use case serves it and the supporting information does not list it", problems)

    def test_the_supporting_information_never_repeats_a_covered_id(self) -> None:
        problems = run(model=MODEL + "| FBK-01 | Twice |\n")
        self.assertIn("README.md: the supporting information lists FBK-01, which a use case already covers", problems)

    def test_the_model_and_the_file_agree_on_the_name(self) -> None:
        problems = run(USE_CASE.replace("# UC-20 — Send feedback", "# UC-20 — Give feedback"))
        self.assertIn("UC-20: README.md names it 'Send feedback', its file 'Give feedback'", problems)


if __name__ == "__main__":
    unittest.main()
