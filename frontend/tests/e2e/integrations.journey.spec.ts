import { test } from './support/api-guard';

// integrations: the @e2e scenarios from backend/apps/integrations/app.md. None of the three
// features is built on the .NET stack (INT-01 to INT-03 are `pending` in the app's
// requirements table, release 3): the API has no webhook, ticket export or audit stream
// route, and no screen offers one. Each stays test.fixme, with its scenario ID in the title,
// until the feature lands; then the journey is written here.

test.describe('integrations journeys @seb', () => {
  test.fixme('INT-S1: A signed webhook is delivered from the outbox with a delivery log', () => {
    // not built: INT-01 (signed webhooks with a delivery log)
  });

  test.fixme('INT-S3: Actions export as tickets', () => {
    // not built: INT-02 (ticket export for actions)
  });

  test.fixme("INT-S4: Audit events stream to the customer's SIEM", () => {
    // not built: INT-03. In this edition the administrator configures SEB's own SIEM endpoint.
  });
});
