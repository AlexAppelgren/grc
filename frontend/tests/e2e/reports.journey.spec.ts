import { test } from './support/api-guard';

// reports: the @e2e scenarios from backend/apps/reports/app.md. None of the three features
// is built on the .NET stack (REP-01 to REP-03 are `pending` in the app's requirements table,
// release 3): the API has no dashboard, committee pack or import route, its export routes
// answer 501 `not_built` for every kind, and no screen offers any of them. Each stays
// test.fixme, with its scenario ID in the title, until the
// feature lands; then the journey is written here.

test.describe('reports journeys @seb', () => {
  test.fixme("REP-S1: The dashboard shows the officer's figures from keys and categories", () => {
    // not built: REP-01 (the dashboard)
  });

  test.fixme('REP-S2: The committee pack and the exports are produced by jobs', () => {
    // not built: REP-02 (the committee pack and the exports)
  });

  test.fixme('REP-S4: A spreadsheet register imports with a dry run and a mapping asked once per value', () => {
    // not built: REP-03 (the spreadsheet import)
  });
});

// The SEB edition has no tenant exit (docs/seb/SPEC.md section 11), so REP-S5 does not apply
// and has no journey. The other edition's coverage gate
// (backend/scripts/requirements_coverage.py) looks for the scenario's ID in a title here, so
// the title stays as a stub, outside @seb, until that gate reads the edition mark.
test.describe('reports: not in the SEB edition', () => {
  test.fixme('REP-S5: A tenant can leave with everything and have deletion verified', () => {});
});
