"""Tests of the SEB requirements coverage gate's parsers and rules.

`python -m unittest discover -s backend-dotnet/scripts -p "test_*.py"`
"""

from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import requirements_coverage_seb as gate  # noqa: E402

APP_MD = """
| ID | Requirement (condensed; full text in PRD) | Priority | Release | Status | SEB edition |
|----|----|----|----|----|----|
| ID-01 | A person joins | M | R1 | built | changed (SPEC 4.3) |
| ID-05 | Recovery | M | R1 | built | removed (SPEC 4.3) |
| ID-08 | Session limits, `idle` | absolute | M | R1 | built | kept |

### ID-S1 — An invitation carries roles `@integration` (ID-01)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given an admin
```

### ID-S11 — A user sees and revokes their sessions `@integration` `@e2e` (ID-04, AC-ID1, J-1)
SEB edition reads: The person ends the other session.
```gherkin
Given Anna
```

### ID-S17 — Session limits `@integration` (ID-08)
```gherkin
Given a policy
```
"""


def scenario(sid: str, refs: str = "ID-01", *, integration: bool = True, e2e: bool = False, applies: bool = True) -> gate.Scenario:
    return gate.Scenario(sid, integration, e2e, frozenset(refs.split()), applies)


class TestNames(unittest.TestCase):
    def test_one_id(self) -> None:
        self.assertEqual(gate.ids_in_test_name("ID_S3_a_wrong_code_is_refused"), ["ID-S3"])
        self.assertEqual(gate.ids_in_test_name("I18N_S4"), ["I18N-S4"])

    def test_and_shares_the_prefix_or_names_it_again(self) -> None:
        self.assertEqual(gate.ids_in_test_name("CAS_S9_and_S10_a_second_person_signs_off"), ["CAS-S9", "CAS-S10"])
        self.assertEqual(gate.ids_in_test_name("ACC_S11_and_ACC_S14_reach_needs_two_people"), ["ACC-S11", "ACC-S14"])

    def test_ids_in_a_row(self) -> None:
        self.assertEqual(gate.ids_in_test_name("AGT_S16_AGT_S14_the_findings_arrive"), ["AGT-S16", "AGT-S14"])
        self.assertEqual(gate.ids_in_test_name("REG_S1_REG_S2_REG_S4_applicability"), ["REG-S1", "REG-S2", "REG-S4"])

    def test_to_is_a_range_with_both_ends(self) -> None:
        self.assertEqual(gate.ids_in_test_name("REG_S12_to_REG_S15_an_entity"), ["REG-S12", "REG-S13", "REG-S14", "REG-S15"])
        self.assertEqual(gate.ids_in_test_name("WAT_S2_to_S4_x"), ["WAT-S2", "WAT-S3", "WAT-S4"])

    def test_a_name_without_an_id_at_its_start_names_none(self) -> None:
        self.assertEqual(gate.ids_in_test_name("A_principal_is_registered_with_a_step_up"), [])
        self.assertEqual(gate.ids_in_test_name("Health_answers_ok"), [])
        self.assertEqual(gate.ids_in_test_name("The_gate_of_ID_S3_holds"), [])
        self.assertEqual(gate.ids_in_test_name("S3_alone"), [])

    def test_words_after_the_ids_are_not_read(self) -> None:
        self.assertEqual(gate.ids_in_test_name("ID_S3_and_a_person_signs_in"), ["ID-S3"])
        self.assertEqual(gate.ids_in_test_name("ID_S30x_is_not_an_id"), [])

    def test_methods_after_fact_and_theory(self) -> None:
        text = """
    [Fact]
    public async Task ID_S11_a_person_ends_a_session()
    {
    }

    [Theory]
    [InlineData("production", false)]
    [InlineData("local", true)]
    public void NFR_S12_the_guard_refuses(string environment, bool e2e)
    {
    }

    public async Task<Guid> Change(string? draft = null)
    {
    }

    [Fact(Skip = "later")]
    public async Task<int> Later() => 1;
"""
        self.assertEqual(gate.test_names(text), ["ID_S11_a_person_ends_a_session", "NFR_S12_the_guard_refuses", "Later"])


class TestAppMd(unittest.TestCase):
    def test_the_edition_column_is_the_last_cell(self) -> None:
        editions, _, problems = gate.parse_app(APP_MD)
        self.assertEqual(editions, {"ID-01": "changed (SPEC 4.3)", "ID-05": "removed (SPEC 4.3)", "ID-08": "kept"})
        self.assertEqual(problems, [])

    def test_a_row_without_an_edition_value_is_a_problem(self) -> None:
        _, _, problems = gate.parse_app("| ID-01 | A person joins | M | R1 | built |\n| ID-02 | Sign in | M | R1 | built | changed |\n")
        self.assertEqual(len(problems), 2)
        self.assertIn("ID-01", problems[0])

    def test_the_line_below_the_heading_takes_a_scenario_out(self) -> None:
        _, scenarios, problems = gate.parse_app(APP_MD)
        self.assertEqual(problems, [])
        self.assertEqual([(s.id, s.applies) for s in scenarios], [("ID-S1", False), ("ID-S11", True), ("ID-S17", True)])
        self.assertEqual(scenarios[1], gate.Scenario("ID-S11", True, True, frozenset({"ID-04"}), True))
        self.assertFalse(scenarios[2].e2e)

    def test_a_misspelt_mark_is_a_problem(self) -> None:
        text = "### ID-S1 — A title `@integration` (ID-01)\nNot in the SEB edition (SPEC 4.3)\n"
        _, scenarios, problems = gate.parse_app(text)
        self.assertEqual(len(problems), 1)
        self.assertFalse(scenarios[0].applies)

    def test_prd_rows_and_no_journeys(self) -> None:
        self.assertEqual(gate.prd_requirements("| ID-01 | Joins | M | R1 |\n| J-1 | A journey | x |\n| FBK-04 | Lists | M | SEB 1 |\n"), {"ID-01", "FBK-04"})


class TestJourneys(unittest.TestCase):
    def test_a_group_inside_a_seb_group_keeps_its_tag_and_a_fixme_proves_nothing_that_runs(self) -> None:
        text = """
test.describe('watch journeys @seb', () => {
  test.describe('what a person confirms', () => {
    test('WAT-S4 types stay suggestions', async () => {});
  });
  test.fixme('WAT-S8 a source is requested', async () => {});
  test('WAT-S9 the pills keep their order', async () => {});
});
test.describe('not in the edition', () => {
  test('WAT-S1 a second bank', async () => {});
});
"""
        self.assertEqual(gate.seb_journey_ids(text), {"WAT-S4", "WAT-S8", "WAT-S9"})
        self.assertEqual(gate.seb_journey_ids(text, runs_only=True), {"WAT-S4", "WAT-S9"})

    def test_the_tag_is_on_the_describe_or_on_the_test(self) -> None:
        text = """
test.describe.configure({ mode: 'serial' });
test.describe('SEB feedback @seb', () => {
  test('FBK-S1, FBK-S2 a person sends feedback', async ({ page }) => {});
  test.fixme('ID-S46 a guarded action', async ({ page }) => {});
});
test.describe('Identity', () => {
  test('ID-S8 passkey sign-in', async ({ page }) => {});
  test("ID-S49 sign-out @seb", async ({ page }) => {});
});
"""
        self.assertEqual(gate.seb_journey_ids(text), {"FBK-S1", "FBK-S2", "ID-S46", "ID-S49"})


class TestAllowFile(unittest.TestCase):
    def test_an_id_then_a_reason(self) -> None:
        ids, problems = gate.parse_allow("# why\n\nID-S42 # being written\nREP-04 # no scenario yet\n")
        self.assertEqual((ids, problems), (["ID-S42", "REP-04"], []))

    def test_a_line_without_a_reason_or_an_id_is_a_problem(self) -> None:
        ids, problems = gate.parse_allow("ID-S42\nID-S43 # \nsomething # else\n")
        self.assertEqual(ids, [])
        self.assertEqual(len(problems), 3)


class TestRules(unittest.TestCase):
    requirements = {"ID-01", "ID-05"}
    editions = {"ID-01": "kept", "ID-05": "removed (SPEC 4.3)"}

    def problems(self, scenarios: list[gate.Scenario], tested: dict[str, str], allowed: list[str], journeys: set[str] | None = None) -> list[str]:
        return gate.check(self.requirements, self.editions, scenarios, tested, journeys or set(), allowed)[0]

    def test_a_tested_scenario_and_a_removed_requirement_pass(self) -> None:
        problems, counts = gate.check(self.requirements, self.editions, [scenario("ID-S1"), scenario("ID-S2", "ID-05", applies=False)], {"ID-S1": "T: ID_S1_x"}, set(), [])
        self.assertEqual(problems, [])
        self.assertIn("2 requirements (1 removed), 2 scenarios (1 not in the edition); 1 applying @integration: 1 with a .NET test, 0 allowed, 0 missing", counts)

    def test_an_applying_scenario_without_a_test_fails_unless_allowed(self) -> None:
        scenarios = [scenario("ID-S1"), scenario("ID-S2")]
        self.assertEqual(len(self.problems(scenarios, {"ID-S1": "T"}, [])), 1)
        self.assertEqual(self.problems(scenarios, {"ID-S1": "T"}, ["ID-S2"]), [])

    def test_an_e2e_only_scenario_needs_no_dotnet_test(self) -> None:
        self.assertEqual(self.problems([scenario("ID-S1"), scenario("ID-S2", integration=False, e2e=True)], {"ID-S1": "T"}, []), [])

    def test_the_allow_file_only_shrinks(self) -> None:
        stale = self.problems([scenario("ID-S1")], {"ID-S1": "T: ID_S1_x"}, ["ID-S1"])
        self.assertEqual(len(stale), 1)
        self.assertIn("delete the line", stale[0])
        self.assertEqual(len(self.problems([scenario("ID-S1")], {"ID-S1": "T"}, ["ID-S9"])), 1)
        self.assertEqual(len(self.problems([scenario("ID-S1"), scenario("ID-S2")], {"ID-S1": "T"}, ["ID-S2", "ID-S2"])), 1)
        self.assertEqual(len(self.problems([scenario("ID-S1"), scenario("ID-S2", applies=False)], {"ID-S1": "T"}, ["ID-S2"])), 1)

    def test_a_test_or_journey_naming_an_unknown_or_dropped_scenario_fails(self) -> None:
        scenarios = [scenario("ID-S1", e2e=True), scenario("ID-S2", applies=False), scenario("ID-S3")]
        tested = {"ID-S1": "T", "ID-S3": "T"}
        self.assertEqual(len(self.problems(scenarios, tested | {"ID-S99": "T: ID_S99_x"}, [])), 1)
        self.assertEqual(len(self.problems(scenarios, tested | {"ID-S2": "T: ID_S2_x"}, [])), 1)
        self.assertEqual(self.problems(scenarios, tested, [], {"ID-S1"}), [])
        self.assertEqual(len(self.problems(scenarios, tested, [], {"ID-S1", "ID-S2", "ID-S3", "ID-S99"})), 3)

    def test_an_applying_requirement_needs_an_applying_scenario(self) -> None:
        dropped = [scenario("ID-S1", applies=False)]
        self.assertEqual(len(self.problems(dropped, {}, [])), 1)
        self.assertEqual(self.problems(dropped, {}, ["ID-01"]), [])
        self.assertEqual(len(self.problems([scenario("ID-S1")], {"ID-S1": "T"}, ["ID-01"])), 1)

    def test_a_requirement_in_no_table_fails(self) -> None:
        found = gate.check({"ID-01", "ID-02"}, {"ID-01": "kept"}, [scenario("ID-S1")], {"ID-S1": "T"}, set(), [])[0]
        self.assertEqual(len(found), 1)
        self.assertIn("ID-02", found[0])

    def test_a_scenario_that_names_only_removed_requirements_cannot_apply(self) -> None:
        found = self.problems([scenario("ID-S1"), scenario("ID-S2", "ID-05")], {"ID-S1": "T", "ID-S2": "T"}, [])
        self.assertEqual(len(found), 1)
        self.assertIn("ID-S2", found[0])


if __name__ == "__main__":
    unittest.main()
