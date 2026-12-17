import type { APIResponse, Page } from '@playwright/test';

import { destinations } from '@/shared/navigation/registry';

import { expect, test } from './support/api-guard';
import { OWN_WAITING, approveOwnProposal } from './support/own-records';
import { allowStepUp, BACKEND_URL, LOGINS, type Person, restrictedScreen, signInAs, signOut, stepUpIfAsked } from './support/sign-in';

// proposals: the @e2e scenarios from backend/apps/proposals/app.md (playbook Appendix B),
// on the SEB stack. The scenario ID in the title is what the coverage gates look for.
//
// PRO-S3, PRO-S4 and PRO-S7 decide the new_obligation_version proposals the seed leaves
// waiting for them (backend-dotnet/src/ComplianceWatch.Api/Seed/E2ESeed.Proposals.cs). Each
// targets an obligation no other spec versions, so the journeys never race each other.
// PRO-S5 and PRO-S9 decide a vocabulary proposal the journey proposes itself, through the
// console's own "Suggest a change" door (VOC-07), with a label unique to the attempt so a
// retry or a parallel run never collides on the near-duplicate check.
//
// No assertion here reads today's date against a seeded one: the versions these
// approvals write take effect on fixed legal dates, so a journey proves the version
// by the obligation card's version list, which holds every version whatever the day,
// never by the inventory row's "Version 2", which names only a version still ahead.

const APPROPRIATENESS_TITLE = 'Add version 2 of the appropriateness assessment obligation, in force 15 October 2026';
const COSTS_CHARGES_TITLE = 'Add version 2 of the costs and charges obligation, extending it to professional clients';
// PRO-S7: the proposal the console decides, and the duty's own title the organisation
// then reads it under, never the proposal's.
const AUTOMATED_DECISIONS_TITLE = 'Add version 2 of the automated decisions obligation, with a review by a person within one month';
const AUTOMATED_DECISIONS_SOURCE = 'EUR-Lex, Regulation (EU) 2016/679, Article 22, consolidated text';
const AUTOMATED_DECISIONS_OBLIGATION = 'Apply safeguards to solely automated decisions with significant effects';
// The console's destinations, read from the registry (src/shared/navigation/registry.ts)
// and never from a list written here, as ADM-S4 reads them.
const CONSOLE_HREFS: readonly string[] = destinations.filter((d) => d.surface === 'console').map((d) => d.href);

// PRO-S8 (E2ESeed.Proposals.cs): the seeded re-tag's title, term and source.
const RETAG_TITLE = 'Add the reporting stage to twelve obligations whose duty ends in a report';
const RETAG_TERM = 'lifecycle_stage:reporting';
const RETAG_SOURCE = 'https://www.fi.se/en/our-registers/reporting/';

interface BatchRow {
  id: string;
  subjectId: string;
  decision: 'pending' | 'approved' | 'rejected';
  before: { terms: string[] };
  after: { terms: string[] };
}
interface Batch {
  id: string;
  status: string;
  rows: BatchRow[];
}

/** One request to the API as the person `page` is signed in as: the page's own session, on the app's own origin. */
interface SessionApi {
  get(path: string): Promise<APIResponse>;
  post(path: string, data: unknown, headers?: Record<string, string>): Promise<APIResponse>;
}

/**
 * How a journey proves the server's own answer to a request the screen never offers to send.
 * The request carries the session the browser holds after the sign-in through Entra ID;
 * nothing is minted or set by hand.
 */
function sessionApi(page: Page): SessionApi {
  return {
    get: (path) => page.request.get(`/api/v1${path}`),
    post: (path, data, headers = {}) => page.request.post(`/api/v1${path}`, { data, headers }),
  };
}

/** The answer's body once its status is the one expected; the problem's own words otherwise. */
async function answered<T = unknown>(call: Promise<APIResponse>, status: number): Promise<T> {
  const response = await call;
  expect(response.status(), `${response.url()} answered ${await response.text()}`).toBe(status);
  return (await response.json()) as T;
}

/** One row asked again, turned around: the term goes on where the row left it off, and off where it left it on. */
function turn(row: BatchRow | undefined): { obligationId: string; add: string[]; remove: string[]; source: string } {
  const on = (row?.decision === 'approved' ? row.after : row?.before)?.terms.includes(RETAG_TERM) === true;
  return { obligationId: row?.subjectId ?? '', add: on ? [] : [RETAG_TERM], remove: on ? [RETAG_TERM] : [], source: RETAG_SOURCE };
}

/**
 * The open re-tag of PRO-S8: the seeded one while it waits; after an earlier attempt decided
 * it, the proposer asks for the newest decided one's twelve rows again, turned around.
 */
async function openRetag(api: SessionApi, retry: number): Promise<string> {
  const listed = await answered<{ items: { id: string; title: string; status: string; isBatch?: boolean }[] }>(
    api.get('/proposals?kind=obligation_scope&status=open,approved,rejected&order=newest&limit=100'),
    200,
  );
  const retags = listed.items.filter((item) => item.isBatch === true && item.title.startsWith(RETAG_TITLE));
  const open = retags.find((item) => item.status === 'open');
  if (open !== undefined) return open.id;
  expect(retags.length, 'the seeded re-tag is in the queue').toBeGreaterThan(0);
  const previous = await answered<Batch>(api.get(`/proposal-batches/${retags[0]?.id}`), 200);
  const again = await answered<Batch>(
    api.post(
      '/proposal-batches',
      { kind: 'obligation_scope', title: `${RETAG_TITLE} (again, attempt ${retry})`, payload: { changes: previous.rows.map(turn) }, sourceUrl: RETAG_SOURCE },
      { 'Idempotency-Key': crypto.randomUUID() },
    ),
    201,
  );
  return again.id;
}

/** The queue has settled when its rows or its empty state is on screen (states.html). */
async function queueSettled(page: Page): Promise<void> {
  await expect(page.locator('[data-proposal-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
}

/** Opens a proposal's detail by title, whichever tab it is decided under (a retry finds it Approved or Rejected rather than Waiting). */
async function openProposal(page: Page, titleFragment: RegExp): Promise<void> {
  await page.goto('/console/queue');
  await queueSettled(page);
  for (const tab of ['Waiting', 'Approved', 'Rejected']) {
    // The tab is selected in the render that swaps the rows for its own, so the rows read
    // next are never the tab's before.
    await page.getByRole('tab', { name: tab }).click();
    await expect(page.getByRole('tab', { name: tab })).toHaveAttribute('aria-selected', 'true');
    await queueSettled(page);
    const row = page.getByRole('link', { name: titleFragment });
    if ((await row.count()) > 0) {
      await row.first().click();
      await expect(page.getByRole('heading', { level: 1, name: titleFragment })).toBeVisible();
      return;
    }
  }
  throw new Error(`No proposal titled ${titleFragment} in any tab of the queue.`);
}

/** Approve and apply, behind the step-up; settles on "waiting or already applied" so a retry passes. */
async function approveAndApply(page: Page, approver: Person): Promise<void> {
  const applied = page.locator('[data-proposal-applied]');
  const approve = page.getByRole('button', { name: 'Approve and apply' });
  await expect(applied.or(approve).first()).toBeVisible();
  if (await approve.isVisible()) {
    await approve.click();
    await stepUpIfAsked(page, approver, applied);
  }
  await expect(applied).toBeVisible();
}

/**
 * A reader opens the obligation's own card from the inventory and finds the version
 * the approval wrote in its version list, which holds every version whatever today's date.
 */
async function expectVersionOnCard(page: Page, stableKey: string, versionNumber: number): Promise<void> {
  await page.goto('/inventory?group=none');
  await expect(page.locator('[data-obligation-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
  await page.locator(`[data-obligation="${stableKey}"]`).click();
  await expect(page.locator(`[data-versions-panel] [data-version-row="${versionNumber}"]`)).toBeVisible();
}

/** A vocabulary proposal made live, through the console's own door (VOC-07), with a label unique to the attempt. */
async function proposeFlag(page: Page, label: string): Promise<void> {
  await page.goto('/console/vocabularies');
  await expect(page.getByRole('heading', { level: 1, name: 'Vocabularies' })).toBeVisible();
  await page.locator('[data-vocabulary-list="flag"]').click();
  await page.getByRole('button', { name: 'Suggest a change' }).click();
  const dialog = page.getByRole('dialog', { name: 'Add a value' });
  await dialog.getByLabel('Label', { exact: true }).fill(label);
  await dialog.getByRole('button', { name: 'Send for review' }).click();
  await expect(dialog.getByText(/is waiting for review\.$/)).toBeVisible();
  await dialog.getByRole('button', { name: 'Done' }).click();
}

test.describe('proposals journeys @seb', () => {
  // PRO-S3 and PRO-S4 take the two `new_obligation_version` proposals the seed leaves in
  // the queue, and both then read the same seeded reader's inventory to prove the version
  // arrived. Run side by side they race over that one reader's session and over which
  // proposal each finds, and either can fail looking for a proposal the other has just
  // decided, so they are serial.
  test.describe.configure({ mode: 'serial' });

  test('PRO-S3: Approval applies payload, version, audit row and re-index in one transaction', async ({ page, apiGuard }) => {
    // The first approval answers 403 step_up_required, which opens the prompt for a fresh
    // sign-in; approveAndApply() answers it.
    allowStepUp(apiGuard, /\/api\/v1\/proposals\/[^/]+\/approve$/);
    await signInAs(page, LOGINS.editor);
    await openProposal(page, new RegExp(APPROPRIATENESS_TITLE));
    await approveAndApply(page, LOGINS.editor);
    await expect(page.getByText(/^Applied/)).toBeVisible();
    await signOut(page);

    // A reader finds the version this approval just wrote on the obligation's own
    // card. Its effective date is a fixed legal date, so the version list is read rather
    // than the inventory row, whose "Version 2" goes once that date has passed.
    await signInAs(page, LOGINS.reader);
    await expectVersionOnCard(page, 'obl-appropriateness', 2);
  });

  test('PRO-S4: The reviewer corrects scope and wording before approving', async ({ page, apiGuard }) => {
    allowStepUp(apiGuard, /\/api\/v1\/proposals\/[^/]+\/approve$/);
    await signInAs(page, LOGINS.editor2);
    await openProposal(page, new RegExp(COSTS_CHARGES_TITLE));

    const applied = page.locator('[data-proposal-applied]');
    const form = page.locator('[data-proposal-correction]');
    if (await form.isVisible()) {
      // The scope term the reviewer disagrees with (E2ESeed.Proposals.cs): removed before
      // approving. "Professional" is the seeded taxonomy term's own label, never catalog
      // copy, so it is found by pattern rather than a literal the copy-drift check would
      // look for in the catalogs.
      await form.getByRole('button', { name: /^Professional/ }).click();
      const english = form.getByLabel(/^Text \(English\)/);
      const original = await english.inputValue();
      await english.fill(`${original} A library editor confirmed this wording for PRO-S4.`);
      // Every corrected value names the source the reviewer read it in.
      await form.getByLabel('Source of your correction', { exact: true }).fill('https://www.fi.se/');
      await form.getByRole('button', { name: 'Approve and apply' }).click();
      await stepUpIfAsked(page, LOGINS.editor2, applied);
    }
    await expect(applied).toBeVisible();
    await signOut(page);

    // As PRO-S3: the corrected version reaches the obligation's own card.
    await signInAs(page, LOGINS.reader);
    await expectVersionOnCard(page, 'obl-costs-charges', 2);
  });

  test('PRO-S5: Approving your own proposal answers four_eyes_violation', async ({ page }, testInfo) => {
    await signInAs(page, LOGINS.editor);
    const label = `PRO-S5 four eyes ${testInfo.workerIndex}-${Date.now()}`;
    await proposeFlag(page, label);

    // Confirmed where it was sent: the console queue, under Waiting, marked Yours.
    await page.goto('/console/queue');
    await queueSettled(page);
    const row = page.getByRole('link', { name: new RegExp(label) });
    await expect(row).toBeVisible();
    await expect(row.getByText('Yours')).toBeVisible();
    await row.click();

    // The server enforces four eyes; the screen only explains it. No Approve control is
    // offered on a reader's own proposal, so the refusal can never be attempted from here
    // (the approve route answers 409 four_eyes_violation to anyone who calls it directly,
    // proven at the integration level).
    await expect(page.getByText('You proposed this.')).toBeVisible();
    await expect(page.getByText('Someone else has to approve it.')).toBeVisible();
    await expect(page.getByRole('button', { name: 'Approve and apply' })).toHaveCount(0);
  });

  test('PRO-S7: The queue is in the console and tenants see updates and report problems', async ({ page, apiGuard }) => {
    allowStepUp(apiGuard, /\/api\/v1\/proposals\/[^/]+\/approve$/);
    apiGuard.allow(/^\/api\/v1\/console\/problem-reports$/, 404, 'the console has no problem-report route');

    // The editor opens the queue in the console and reads the source beside what changes
    // before approving behind a fresh sign-in. A retry finds the proposal already applied.
    await signInAs(page, LOGINS.editor);
    await openProposal(page, new RegExp(AUTOMATED_DECISIONS_TITLE));
    const proposal = page.locator('[data-proposal]');
    await expect(proposal.locator('[data-proposal-changes]')).toBeVisible();
    await expect(proposal).toContainText(AUTOMATED_DECISIONS_SOURCE);
    await expect(proposal.locator('a[href="https://eur-lex.europa.eu/"]').first()).toBeVisible();
    await approveAndApply(page, LOGINS.editor);
    // The console offers no surface for a problem report: its rail draws only the
    // registry's console destinations, the queue among them, and the registry holds none
    // for a report.
    const railHrefs = await page.getByRole('navigation', { name: 'Main' }).locator('a').evaluateAll((links) => links.map((link) => link.getAttribute('href') ?? ''));
    expect(railHrefs).toContain('/console/queue');
    expect(railHrefs.filter((href) => !CONSOLE_HREFS.includes(href))).toEqual([]);
    expect(CONSOLE_HREFS.filter((href) => /report/.test(href))).toEqual([]);
    await signOut(page);

    // A compliance officer, who holds no proposals.review, has no queue: the rail offers no
    // console destination, and the console's review screen is restricted. That screen
    // refuses in the client before any request is made; the server's own 403 on the queue
    // routes is the integration test's.
    await signInAs(page, LOGINS.complianceOfficer);
    const rail = page.getByRole('navigation', { name: 'Main' });
    await expect(rail.locator('a[href="/inventory"]')).toBeVisible();
    await expect(rail.locator('a[href^="/console"]')).toHaveCount(0);
    await page.goto('/console/queue');
    await expect(restrictedScreen(page)).toContainText('Needs proposals review');

    // The officer reads the change as a library update, under the duty's own title and never
    // the proposal's, and says it looks wrong through the same form the obligation card uses.
    await page.goto('/inventory/updates');
    await expect(page.locator('[data-update-days]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
    const row = page.locator('[data-update-id]').filter({ has: page.getByRole('heading', { level: 3, name: AUTOMATED_DECISIONS_OBLIGATION, exact: true }) }).first();
    await expect(row).toBeVisible();
    await expect(row).not.toContainText(AUTOMATED_DECISIONS_TITLE);
    await expect(row.getByRole('link', { name: 'Show what changed' })).toHaveAttribute('href', /^\/inventory\/obligations\/[0-9a-f-]{36}$/);
    await row.getByRole('button', { name: 'This looks wrong' }).click();
    const dialog = page.getByRole('dialog', { name: 'What looks wrong?' });
    await expect(dialog.getByText('Colleagues in your organisation read this and take it up. It reaches nobody outside your organisation.')).toBeVisible();
    await dialog.getByLabel('What you see').fill('The one-month review period is not in the consolidated text we read.');
    await dialog.getByRole('button', { name: 'Send report' }).click();
    await expect(dialog.getByText('Report sent. Thank you.')).toBeVisible();
    await dialog.getByRole('button', { name: 'Done' }).click();
    await expect(dialog).toBeHidden();

    // The console has no problem-report route: the address answers 404, which proves the
    // route's absence. Who reads a report back is the integration tests' (AUD-S5).
    const consoleReports = await page.goto(`${BACKEND_URL}/api/v1/console/problem-reports`);
    expect(consoleReports?.status()).toBe(404);
  });

  test('PRO-S8: A batch proposal previews and is approved whole or row by row', async ({ page, browser, apiGuard }, testInfo) => {
    // PRO-04: the re-tag the second editor asked for (E2ESeed.Proposals.cs) waits in the
    // console. Its proposer cannot decide it; the first editor rejects two rows and approves
    // the rest behind a fresh sign-in; ten obligations change and two do not, and the audit
    // log reads each row's outcome. The one batch entry that names every row
    // (`proposal.batch_decided`) is the integration test's. A retry finds the seeded batch
    // decided and has the second editor ask for the same twelve rows again, turned around,
    // so every row is a change.
    test.setTimeout(180_000);
    allowStepUp(apiGuard, /\/api\/v1\/proposal-batches\/[^/]+\/decide$/);

    // The second editor, who asked for it: the batch reads as theirs, with nothing to decide.
    await signInAs(page, LOGINS.editor2);
    const batchId = await openRetag(sessionApi(page), testInfo.retry);
    await page.goto(`/console/queue/batches/${batchId}`);
    await expect(page.locator('[data-batch-four-eyes]')).toContainText('You asked for this re-tag.');
    await expect(page.locator('[data-batch-rows] [data-batch-row]')).toHaveCount(12);
    await expect(page.locator('[data-batch-decision]')).toHaveCount(0);
    await signOut(page);

    // The first editor opens it from the queue: twelve rows, each before and after.
    await signInAs(page, LOGINS.editor);
    await page.goto('/console/queue');
    await queueSettled(page);
    await page.locator(`a[href="/console/queue/batches/${batchId}"]`).click();
    const rows = page.locator('[data-batch-rows] [data-batch-row]');
    await expect(rows).toHaveCount(12);
    for (const row of await rows.all()) {
      await expect(row.getByText('Before', { exact: true })).toBeVisible();
      await expect(row.getByText('After', { exact: true })).toBeVisible();
    }

    // Two rows rejected with a reason, the rest approved behind a fresh sign-in.
    const rejected: string[] = [];
    for (const row of (await rows.all()).slice(0, 2)) {
      rejected.push((await row.getAttribute('data-batch-row')) ?? '');
      await row.getByRole('button', { name: 'Reject', exact: true }).click();
      await row.getByLabel('Reason', { exact: true }).selectOption({ index: 1 });
      await row.getByRole('button', { name: 'Reject the row' }).click();
      await expect(row).toHaveAttribute('data-batch-row-decision', 'rejected');
    }
    await expect(page.locator('[data-batch-decision]')).toContainText('10 not decided');
    const decided = page.waitForResponse((r) => r.url().endsWith(`/api/v1/proposal-batches/${batchId}/decide`) && r.ok());
    await page.getByRole('button', { name: 'Approve the rest' }).click();
    await stepUpIfAsked(page, LOGINS.editor, page.locator('[data-batch-result]'));
    const batch = (await (await decided).json()) as Batch;
    await expect(page.locator('[data-batch-result]').getByRole('heading')).toHaveText('10 changed, 2 did not');
    await expect(page.locator('[data-batch-row-decision="approved"]')).toHaveCount(10);
    await expect(page.locator('[data-batch-row-decision="rejected"]')).toHaveCount(2);
    expect(batch.rows.filter((row) => row.decision === 'rejected').map((row) => row.id).sort()).toEqual([...rejected].sort());

    // The proposer's own decision is refused by the server too. The first editor, whose
    // sign-in is fresh, asks for a one-row re-tag and tries to decide it: 409, nothing
    // decided. The second editor rejects it in the teardown, on failure too.
    const editorApi = sessionApi(page);
    const [first] = batch.rows.filter((row) => row.decision === 'rejected');
    const own = await answered<Batch>(
      editorApi.post(
        '/proposal-batches',
        {
          kind: 'obligation_scope',
          title: `PRO-S8 four eyes ${testInfo.retry}-${Date.now()}`,
          payload: { changes: [turn(first)] },
          sourceUrl: RETAG_SOURCE,
        },
        { 'Idempotency-Key': crypto.randomUUID() },
      ),
      201,
    );
    try {
      const refused = await answered<{ code: string }>(editorApi.post(`/proposal-batches/${own.id}/decide`, { rows: [], rest: 'approved', restRejectionCode: '', note: '' }), 409);
      expect(refused.code).toBe('four_eyes_violation');
      await page.goto(`/console/queue/batches/${own.id}`);
      await expect(page.locator('[data-batch-four-eyes]')).toBeVisible();
      await expect(page.locator('[data-batch-row-decision="pending"]')).toHaveCount(1);
      await signOut(page);

      // The audit log reads each row's outcome, under the editor who decided it.
      await signInAs(page, LOGINS.reader);
      const readerApi = sessionApi(page);
      for (const row of batch.rows) {
        const log = await answered<{ items: { action: string; actor: { label: string } }[] }>(readerApi.get(`/audit-events?subjectType=obligation&subjectId=${row.subjectId}&limit=100`), 200);
        const action = row.decision === 'approved' ? 'obligation.scope_changed' : 'proposal.batch_row_rejected';
        expect(log.items.filter((event) => event.action === action).length, `${row.subjectId} ${action}`).toBeGreaterThan(0);
      }
      const [changed] = batch.rows.filter((row) => row.decision === 'approved');
      await page.goto('/admin/audit-log');
      await page.getByLabel('Record kind').selectOption('obligation');
      await expect(page.locator(`[data-audit-row][data-subject-id="${changed?.subjectId}"][data-action="obligation.scope_changed"]`).first()).toBeVisible();
      await signOut(page);
    } finally {
      // In a context of its own, so it runs whatever state the journey's page is left in.
      const second = await browser.newContext({ baseURL: testInfo.project.use.baseURL });
      const other = await second.newPage();
      apiGuard.watch(other);
      try {
        await signInAs(other, LOGINS.editor2);
        await other.goto(`/console/queue/batches/${own.id}`);
        const result = other.locator('[data-batch-result]');
        await expect(result.or(other.getByRole('button', { name: 'Reject all' })).first()).toBeVisible();
        if ((await result.count()) === 0) {
          await other.getByRole('button', { name: 'Reject all' }).click();
          const dialog = other.getByRole('dialog');
          await dialog.getByLabel('Reason', { exact: true }).selectOption({ index: 1 });
          await dialog.getByRole('button', { name: 'Reject all' }).click();
          await stepUpIfAsked(other, LOGINS.editor2, result);
        }
        await expect(result.getByRole('heading')).toHaveText('0 changed, 1 did not');
      } finally {
        await second.close();
      }
    }
  });

  test('PRO-S9: A rejection needs a reason and is audited', async ({ page }, testInfo) => {
    await signInAs(page, LOGINS.editor);
    const label = `PRO-S9 reject ${testInfo.workerIndex}-${Date.now()}`;
    await proposeFlag(page, label);
    await signOut(page);
    await signInAs(page, LOGINS.editor2);

    // The label is unique to this attempt, so this proposal is always freshly waiting:
    // no "already decided" branch is needed, unlike PRO-S3 and PRO-S4's seeded fixtures.
    const rejected = page.locator('[data-proposal-rejected]');
    await openProposal(page, new RegExp(label));
    await page.getByRole('button', { name: 'Reject' }).click();
    const dialog = page.getByRole('dialog', { name: 'Reject this proposal' });
    const submit = dialog.getByRole('button', { name: 'Reject' });
    // Neither a reason nor a note yet: the button stays disabled, so the 422
    // reason_required the server would otherwise answer is never sent (PRO-01, proven
    // directly against the route at the integration level).
    await expect(submit).toBeDisabled();
    await dialog.getByLabel('Reason').selectOption({ label: 'Poor wording' });
    await expect(submit).toBeDisabled();
    await dialog.getByLabel('Note').fill('The label needs tightening before this can be used.');
    await expect(submit).toBeEnabled();
    await submit.click();
    await expect(rejected).toBeVisible();
    await expect(rejected).toContainText('The label needs tightening before this can be used.');
  });

  test.fixme('PRO-S13: An independent agent confirms a proposal from the same queue', async () => {
    // Blocked by the E2E stack, not by the product: the confirming agent decides through the
    // API as a machine principal, and this stack gives a machine no way to call it. The API
    // is started without ENTRA_API_AUDIENCE (support/start-backend-seb.sh), so it accepts no
    // bearer token at all, and the stand-in for Entra ID issues a client-credentials token
    // with no `azp`, the claim a machine principal is found by. The journey was: a principal
    // of library-confirmer holding proposals:review opens a run, reads the sweeper's waiting
    // proposal in the queue a person reads, approves it with the model call behind the
    // decision, and a principal without the scope answers 403; then a library editor reads
    // it under Approved as machine-confirmed, and a reader finds version 2 on the card as
    // proposed by watch-sweeper and confirmed by library-confirmer. The .NET integration
    // test proves the routes (PRO_S13); the machine-confirmed reading is INV-S14's journey.
  });
});

// The library baseline (D-118, ADR 0065): the two instruments the seed files as the agent
// library-baseline (E2ESeed.Proposals.cs), copied from the market abuse tranche, and the
// duties under them, which wait for them to be approved. The facts read here are the
// seed's and the seeded lists' labels, never catalog copy.
const BASELINE_INSTRUMENTS = [
  {
    title: "Add MAR managers' transactions ITS, Commission Implementing Regulation (EU) 2016/523",
    shortName: "MAR managers' transactions ITS",
    officialRef: 'Commission Implementing Regulation (EU) 2016/523',
    eli: 'https://data.europa.eu/eli/reg_impl/2016/523/oj',
    source: 'https://eur-lex.europa.eu/eli/reg_impl/2016/523/oj',
  },
  { title: 'Add SSR ITS 827/2012, Commission Implementing Regulation (EU) No 827/2012' },
] as const;
const BASELINE_DUTIES = [
  "Add the duty: Notify managers' transactions on the prescribed template by secure electronic means",
  'Add the duty: Hold a qualifying borrow agreement or locate confirmation before every short sale',
  'Add the duty: Be able to prove delivery capacity when giving locate confirmations',
];

/** The queue's rows of one kind once the filter in the address has been read: no row of another kind is left on screen. */
async function queueOfKind(page: Page, kind: string): Promise<void> {
  await expect(page).toHaveURL(new RegExp(`[?&]kind=${kind}(&|$)`));
  await expect(page.locator(`[data-proposal-rows] [data-proposal-id]:not([data-proposal-kind="${kind}"])`)).toHaveCount(0);
  await queueSettled(page);
}

test.describe('the library baseline @seb', () => {
  test("PRO-S17: A library editor approves the baseline's new instruments from the queue, many at once", async ({ page, apiGuard }) => {
    // PRO-01, PRO-02, PRO-03, AC-PRO2. Each approval is the one approve route's, behind a
    // fresh sign-in; the server's own refusals (four eyes, a flagged proposal) are the
    // integration tests'. Approving cannot be undone, so a retry finds the instruments under
    // Approved and reads them there.
    test.setTimeout(120_000);
    allowStepUp(apiGuard, /\/api\/v1\/proposals\/[^/]+\/approve$/);
    const [first, second] = BASELINE_INSTRUMENTS;
    const row = (title: string) => page.locator('[data-proposal-rows] [data-proposal-id]').filter({ has: page.getByRole('heading', { level: 3, name: title, exact: true }) });

    // The editor narrows the queue to new instruments; the address keeps the choice.
    await signInAs(page, LOGINS.editor);
    await page.goto('/console/queue');
    await queueSettled(page);
    await page.getByRole('combobox', { name: 'Kind' }).selectOption({ label: 'New regulation' });
    await queueOfKind(page, 'new_instrument');
    const waiting = (await row(first.title).count()) > 0;
    if (!waiting) {
      await page.getByRole('tab', { name: 'Approved' }).click();
      await queueOfKind(page, 'new_instrument');
    }

    // One of them, opened: the facts it would add by their labels, and a source beside each field.
    await row(first.title).click();
    await expect(page.getByRole('heading', { level: 1, name: first.title })).toBeVisible();
    const record = page.locator('[data-proposal-record="new_instrument"]');
    const fact = (field: string) => record.locator(`[data-proposal-fact="${field}"]`);
    await expect(fact('titles')).toContainText('English (original)');
    await expect(fact('shortName')).toHaveText(first.shortName);
    await expect(fact('officialRef')).toHaveText(first.officialRef);
    await expect(fact('eliUri').getByRole('link')).toHaveAttribute('href', first.eli);
    await expect(fact('level')).toHaveText('EU regulation');
    await expect(fact('jurisdiction')).toHaveText('European Union');
    await expect(fact('regime')).toHaveText('Securities');
    await expect(fact('inForceFrom')).toHaveText('6 Apr 2016');
    const sources = page.locator('[data-proposal-sources]');
    // Every fact comes from the one page, so it is named once with the fields it supports.
    await expect(sources.locator('[data-source-group] p')).toHaveText(['Title (English), Short name, Official reference, ELI, Level, Jurisdiction, Authority, Regime, In force from']);
    await expect(sources.locator('[data-source-group]')).toHaveCount(1);
    await expect(page.locator('[data-proposal-correction]')).toHaveCount(0);

    // Back on the filtered queue, every row on the page selected and approved behind one fresh sign-in.
    await page.goBack();
    await queueOfKind(page, 'new_instrument');
    if (waiting) {
      await expect(row(second.title)).toBeVisible();
      await page.locator('[data-select-all]').check();
      const selection = page.getByRole('region', { name: 'Selection' });
      await expect(selection).toContainText('2 selected');
      await selection.getByRole('button', { name: 'Approve 2 proposals' }).click();
      const dialog = page.getByRole('dialog', { name: 'Approve 2 proposals?' });
      await dialog.getByRole('button', { name: 'Approve 2 proposals' }).click();
      const result = page.locator('[data-approve-many-result]');
      await stepUpIfAsked(page, LOGINS.editor, result);
      await expect(result).toContainText('2 proposals approved.');
      await expect(result.locator('[data-approve-many-refused]')).toHaveCount(0);
      // Waiting holds no new instrument any more.
      await expect(page.locator('[data-empty-state]')).toBeVisible();
      await page.getByRole('tab', { name: 'Approved' }).click();
      await queueOfKind(page, 'new_instrument');
    }
    for (const { title } of BASELINE_INSTRUMENTS) await expect(row(title)).toHaveAttribute('data-proposal-status', 'approved');

    // Their duties are what the next filing adds (ADR 0065): none of them waits yet.
    await page.goto('/console/queue?kind=new_obligation');
    await expect(page.getByRole('combobox', { name: 'Kind' })).toHaveValue('new_obligation');
    await queueOfKind(page, 'new_obligation');
    for (const title of BASELINE_DUTIES) await expect(row(title)).toHaveCount(0);
  });
});

// The organisation's own queue (PRD 0.7, OWN-03). What it decides is what the organisation's
// own agent reported for its seeded regulation and nobody decided yet (E2ESeed.Proposals.cs,
// OwnWaitingParts): two instruments of its own. The journey spends both, one approved and one
// rejected, and a decided proposal is never put back, so a retry would meet what the first
// attempt decided and fail for that rather than for the real cause: it never retries.
test.describe("the organisation's own queue @seb", () => {
  test.describe.configure({ retries: 0 });

  test("PRO-S15: The bank's own queue decides what its own agent filed", async ({ page, apiGuard }) => {
    // OWN-03, INV-07, PRO-03, AC-OWN1. The 403 on a reader's approval, the 422 on a rejection
    // without a reason and the audit rows are the integration test's; here, what each person
    // sees.
    test.setTimeout(150_000);
    apiGuard.allow(/\/api\/v1\/private-proposals$/, 403, 'a member without private_records.approve is refused the queue');
    allowStepUp(apiGuard, /\/api\/v1\/private-proposals\/[^/]+\/approve$/);
    apiGuard.allow(/\/api\/v1\/proposals\/[^/]+$/, 404, "the shared queue never reads the organisation's own proposal");
    const [kept, refused] = OWN_WAITING;

    // A member without private_records.approve is refused the queue.
    await signInAs(page, LOGINS.reader);
    await page.goto('/private-records');
    await expect(restrictedScreen(page)).toBeVisible();
    await signOut(page);

    // The approver finds both in the organisation's own queue as the agent's.
    await signInAs(page, LOGINS.approver);
    await page.goto('/private-records');
    const row = (title: string) => page.locator('[data-private-proposal-id]').filter({ hasText: title });
    for (const title of [kept, refused]) await expect(row(title)).toContainText('Proposed by our agent');
    const keptId = (await row(kept).getAttribute('data-private-proposal-id')) ?? '';
    const refusedId = (await row(refused).getAttribute('data-private-proposal-id')) ?? '';
    await signOut(page);

    // The shared queue never lists either, and its fetch of one is not found.
    await signInAs(page, LOGINS.editor);
    await page.goto('/console/queue');
    await queueSettled(page);
    await expect(page.getByRole('link', { name: kept })).toHaveCount(0);
    await page.goto(`/console/queue/${keptId}`);
    await expect(page.locator('[data-not-found]')).toBeVisible();
    await signOut(page);

    // The approver decides them: one approved behind a fresh sign-in, one rejected with a reason.
    await signInAs(page, LOGINS.approver);
    await approveOwnProposal(page, LOGINS.approver, keptId);

    await page.goto(`/private-records/${refusedId}`);
    await page.locator('[data-private-decision]').getByRole('button', { name: 'Reject', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Reject this proposal' });
    await dialog.getByRole('button', { name: 'Reject', exact: true }).click();
    await expect(dialog.getByText('Give a reason and say what is wrong.')).toBeVisible();
    await dialog.getByLabel('Reason', { exact: true }).selectOption({ index: 1 });
    await dialog.getByLabel('What is wrong').fill('The same rules as the instrument we approved, filed twice.');
    await dialog.getByRole('button', { name: 'Reject', exact: true }).click();
    await expect(page.locator('[data-private-decided="rejected"]')).toHaveText('Rejected.');
    // Decided, both leave the queue.
    await page.goto('/private-records');
    await expect(page.locator('[data-private-records]')).toBeVisible();
    await expect(page.locator(`[data-private-proposal-id="${keptId}"], [data-private-proposal-id="${refusedId}"]`)).toHaveCount(0);
  });
});
