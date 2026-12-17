import type { Browser, Locator, Page, TestInfo } from '@playwright/test';

import { expect, test, type ApiGuard } from './support/api-guard';
import { seededDateText, seededIsoDay } from './support/dates';
import { allowRegisterEntryPending, openObligation as openPanelObligation, signInElsewhere } from './support/obligation-page';
import { allowStepUp, LOGINS, type Person, signInAs, stepUpIfAsked } from './support/sign-in';
import { followStandard, lockTenantAScope, unlockTenantAScope } from './support/tenant-scope';

// register: the @e2e scenarios from backend/apps/register/app.md (playbook Appendix B).
// Each stays test.fixme until its chunk builds the journey; the scenario ID in
// the title is what the requirements coverage gates look for. Never delete a
// stub: un-fixme it when the journey is real.

// The people of the seeded roster (backend-dotnet, Seed/e2e-logins.json), by the name the screens show.
const OFFICER = LOGINS.complianceOfficer.name;
const OWNER = LOGINS.owner.name;
const APPROVER = LOGINS.approver.name;

// --- c8-ui-applicability-status (REG-S1, REG-S3, REG-S4, REG-S12) ------------------------
// Library titles are rows, so an obligation is found by its stable key and a legal
// entity by the name the seed gave it (backend-dotnet, Seed/E2ESeed.Organisation.cs). Product
// governance spans Example Bank AB and the insurer, and the seed keeps a status row
// for the bank and the fund company; the ISO/IEC 27001 duty spans all three and the
// organisation follows no standard as seeded, so it is reached through the inventory's "All" scope.
const SPANNING = 'obl-product-governance';
const STANDARD = 'iso-iec-27001-2022-conformance';
const BANK = 'Example Bank AB';
const FONDER = 'Example Fonder AB';
const LIV = 'Example Liv Försäkring AB';
// REG-S22: the regulation whose duty for the insurer nobody has answered in the seed
// (Skatteförfarandelagen, the ISK control statements), so What applies offers it to decide.
const SFL = 'sfs-2011-1244';
const SFL_NAME = 'SFL';
// What the seed wrote, which each journey's teardown puts back.
const SPANNING_REASON = 'We both manufacture and distribute instruments.';
// REG-S23: a duty the bank and the insurer both hold, which the seed answers for neither
// company, so its page asks each company its own question and a draft rests on one company.
const ISK_STATEMENTS = 'obl-isk-control-statements';
const FONDER_NOTE = 'Negative target markets are not yet set for the two newest funds.';

async function openObligation(page: Page, stableKey: string, outside = false): Promise<void> {
  // Outside the scope is the inventory's own "All" scope, kept in the URL (D-104).
  await page.goto(outside ? '/inventory?group=none&regime=ai_ict&scope=all' : '/inventory?group=none');
  await expect(page.locator('[data-obligation-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
  await page.locator(`[data-obligation="${stableKey}"]`).click();
  await expect(page.locator(`[data-obligation="${stableKey}"] [data-header-pills]`)).toBeVisible();
  await expect(page.locator('[data-applicability-panel]')).toBeVisible();
}

/** One company's block in "Our position", by the heading that names it. */
function entityBlock(page: Page, entity: string): Locator {
  return page.locator('[data-applicability-panel] [data-position-entity]').filter({ has: page.getByRole('heading', { name: entity, exact: true }) });
}

function applicabilityRow(page: Page, entity: string): Locator {
  return entityBlock(page, entity).locator('[data-applicability-row]');
}

function statusRow(page: Page, entity: string): Locator {
  return entityBlock(page, entity).locator('[data-status-row]');
}

/**
 * Answers for one entity in the one-step dialog: the answer, the reason, then "Set to <answer>".
 * The reason is typed over any suggestion, and a suggestion that arrives later never replaces it.
 */
async function answer(page: Page, entity: string, value: string, reason: string): Promise<void> {
  await applicabilityRow(page, entity).getByRole('button', { name: /^(Decide|Change)$/ }).click();
  const form = page.getByRole('dialog', { name: `Does it apply to ${entity}?` });
  await form.getByRole('button', { name: value, exact: true }).click();
  await form.getByLabel('Reason').fill(reason);
  await form.getByRole('button', { name: `Set to ${value}` }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(page.getByText(`Saved: ${value}.`)).toBeVisible();
}

/** Edits one entity's standing: each field by its label, then Save. */
async function editStanding(page: Page, entity: string, fields: { status?: string; rationale?: string; note?: string }): Promise<Locator> {
  await statusRow(page, entity).getByRole('button', { name: 'Edit' }).click();
  const dialog = page.getByRole('dialog', { name: `Where we stand at ${entity}` });
  await expect(dialog.getByLabel('Compliance status')).toBeVisible();
  if (fields.status !== undefined) await dialog.getByLabel('Compliance status').selectOption({ label: fields.status });
  if (fields.rationale !== undefined) await dialog.getByLabel('How you assessed it').fill(fields.rationale);
  if (fields.note !== undefined) await dialog.getByLabel('Status note').fill(fields.note);
  return dialog;
}

async function saveStanding(page: Page, entity: string, fields: { status?: string; rationale?: string; note?: string }): Promise<void> {
  const dialog = await editStanding(page, entity, fields);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('dialog')).toHaveCount(0);
}

/** A second person in their own browser, held to the same API guard. */
async function secondPerson(browser: Browser, apiGuard: ApiGuard, testInfo: TestInfo, login: Person): Promise<Page> {
  const context = await browser.newContext({ baseURL: testInfo.project.use.baseURL });
  const other = await context.newPage();
  apiGuard.watch(other);
  await signInAs(other, login);
  return other;
}

/** A word no seeded row holds, so a step reads its own write and nobody else's. */
function runMark(testInfo: TestInfo): string {
  return `run ${testInfo.workerIndex}-${testInfo.retry}-${Date.now().toString(36)}`;
}
// --- end c8-ui-applicability-status ------------------------------------------------------

// c8-ui-gaps-risk: the obligations REG-S5 and REG-S6 record their gaps on, each
// found in the inventory under its instrument (apps/library/fixtures). Both
// apply to the organisation: the ESMA warnings with status Gap, costs and charges partly.
const ESMA = 'obl-esma-warnings';
const ESMA_INSTRUMENT = 'esma-35-43-3006';
const COSTS = 'obl-costs-charges';
const COSTS_INSTRUMENT = 'fffs-2017-2';

/** The inventory under one instrument, then one card by stable key: the row's link carries the id. */
async function openGapObligation(page: Page, instrument: string, stableKey: string): Promise<void> {
  await page.goto(`/inventory?group=none&instrument=${instrument}`);
  await expect(page.locator('[data-obligation-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
  await page.locator(`[data-obligation="${stableKey}"]`).click();
  await expect(page.locator('[data-gaps-panel]')).toBeVisible();
}

async function recordGap(page: Page, gap: { title: string; severity: string; target: string; plan: string }): Promise<void> {
  await page.locator('[data-gaps-panel]').getByRole('button', { name: 'Record a gap' }).click();
  const form = page.getByRole('dialog', { name: 'Record a gap' });
  await form.getByLabel('Title').fill(gap.title);
  await form.getByLabel('Severity').selectOption({ label: gap.severity });
  await form.getByLabel('Target date').fill(gap.target);
  await form.getByLabel('Remediation plan').fill(gap.plan);
  await form.getByRole('button', { name: 'Record gap' }).click();
  await expect(form).toHaveCount(0);
}

/** One gap on the obligation's panel, by its title. */
function gapRow(page: Page, title: string): Locator {
  return page.locator('[data-gaps-panel] [data-gap]').filter({ has: page.getByRole('button', { name: title, exact: true }) });
}

function pill(scope: Locator, label: string): Locator {
  return scope.locator('[data-pill]').filter({ hasText: new RegExp(`^${label}$`) }).first();
}

/** Closes a gap still open or under way, from its record; anything else is left as it is. */
async function closeGap(gap: Locator): Promise<void> {
  const page = gap.page();
  if ((await gap.count()) === 0) return;
  const way = gap.locator('[data-gap-way-out]');
  if ((await way.count()) === 0) await gap.locator('[data-gap-toggle]').click();
  const start = way.getByRole('button', { name: 'Start remediation' });
  if (await start.isVisible()) {
    await start.click();
    await expect(pill(gap, 'Remediating')).toBeVisible();
  }
  const close = way.getByRole('button', { name: 'Close gap' });
  if (!(await close.isVisible())) return;
  await close.click();
  await page.getByRole('dialog', { name: 'Close this gap?' }).getByRole('button', { name: 'Close gap' }).click();
  await expect(pill(gap, 'Closed')).toHaveAttribute('data-pill', 'positive');
}

// --- c8-ui-soa-j10 (REG-S13 to REG-S16) --------------------------------------------------
// Units are the bank's own words, so each run pastes invented references no other run
// holds. The scope steps are FP-S16's (taxonomy.journey.spec.ts): the seeded standard's
// term, which the organisation does not follow as seeded, and the same door in and out of the scope.
const CERTIFIED = 'Certified';

function unitsPanel(page: Page): Locator {
  return page.locator('[data-units-panel]');
}

function unitRow(page: Page, reference: string): Locator {
  return unitsPanel(page).locator('[data-unit-id]').filter({ has: page.getByText(reference, { exact: true }) });
}

/** A reference stem no seeded row and no other run holds. */
function unitPrefix(testInfo: TestInfo): string {
  return `T${testInfo.workerIndex}${testInfo.retry}${Date.now().toString(36).toUpperCase()}`;
}

/** Example Bank AB follows the standard with the reason "Certified", as every units journey needs. */
async function bankFollowsTheStandard(page: Page): Promise<void> {
  const row = applicabilityRow(page, BANK);
  await expect(row.locator('[data-pill]')).toBeVisible();
  const follows = (await row.locator('[data-pill]').textContent()) === 'Applies' && (await row.getByText(CERTIFIED, { exact: true }).count()) > 0;
  if (!follows) await answer(page, BANK, 'Applies', CERTIFIED);
  await expect(unitsPanel(page).getByLabel('Legal entity')).toBeVisible();
}

/** The bank's answer back to "Not assessed", as the seed left it; its units stay, unlisted. */
async function bankLeavesTheStandard(page: Page, mark: string): Promise<void> {
  await openObligation(page, STANDARD, true);
  const pill = applicabilityRow(page, BANK).locator('[data-pill]');
  await expect(pill).toBeVisible();
  if ((await pill.textContent()) !== 'Not assessed') await answer(page, BANK, 'Not assessed', `Reset after the units journeys (${mark}).`);
}

/** Pastes the lines for the bank and waits for the dry run, which stores nothing. */
async function pasteUnits(page: Page, lines: readonly string[]): Promise<Locator> {
  await unitsPanel(page).getByRole('button', { name: 'Paste units' }).click();
  const dialog = page.getByRole('dialog', { name: `Paste units for ${BANK}` });
  await dialog.getByLabel('One unit per line').fill(lines.join('\n'));
  await dialog.getByRole('button', { name: 'Check the lines' }).click();
  const dry = page.getByRole('dialog', { name: 'Check before you create' });
  await expect(dry.locator('[data-paste-dry-run]')).toBeVisible();
  return dry;
}

/** The paste commits and bulk decision calls the page sends, so "one call" is proved on the wire. */
function unitWrites(page: Page): { commits: string[]; decisionCalls: string[] } {
  const writes = { commits: [] as string[], decisionCalls: [] as string[] };
  page.on('request', (request) => {
    if (request.method() !== 'POST') return;
    const path = new URL(request.url()).pathname;
    if (path.endsWith('/units/paste') && (request.postDataJSON() as { dryRun?: boolean }).dryRun === false) writes.commits.push(path);
    if (path === '/api/v1/applicability') writes.decisionCalls.push(path);
  });
  return writes;
}

/** The Statement of Applicability tab of the bank's units. */
async function openStatement(page: Page): Promise<Locator> {
  await unitsPanel(page).getByRole('tab', { name: 'Statement of Applicability' }).click();
  const soa = unitsPanel(page).locator('[data-soa]');
  await expect(soa.locator('[data-soa-conformance]')).toBeVisible();
  return soa;
}

function standardTerm(page: Page): Locator {
  return page.locator('[data-dimension="standard"] [data-term="iso_iec_27001"]');
}

/** Opens the scope as the officer, withdrawing a request of theirs that is still waiting. */
async function officerStartsClean(page: Page): Promise<void> {
  await page.goto('/admin/footprint');
  const mine = page.locator('[data-pending-request]').filter({ hasText: /You requested this on/ });
  await expect(mine.or(page.locator('[data-footprint-dimensions]')).first()).toBeVisible();
  if ((await mine.count()) > 0) {
    await mine.getByRole('button', { name: 'Withdraw' }).click();
    await expect(page.getByText('Withdrawn.', { exact: true })).toBeFocused();
    await expect(page.locator('[data-pending-request]')).toHaveCount(0);
  }
}

/** Sends the drafted scope change once its counted preview has loaded. */
async function sendDraft(page: Page, heading: string): Promise<void> {
  const draft = page.locator('[data-draft-preview]');
  await expect(draft.getByRole('heading', { name: heading })).toBeVisible();
  await expect(draft.getByText('Loading…')).toHaveCount(0);
  await draft.getByRole('button', { name: 'Request approval' }).click();
  await expect(page.getByText('Sent for approval.', { exact: true })).toBeFocused();
}

/** The second person approves the waiting scope change with a fresh sign-in at Entra ID. */
async function approveWithStepUp(approver: Page): Promise<void> {
  await approver.goto('/admin/footprint');
  await approver.locator('[data-pending-request]').getByRole('button', { name: 'Approve' }).click();
  await approver.getByRole('dialog', { name: /^Approve ".+"\?$/ }).getByRole('button', { name: 'Approve and confirm' }).click();
  // Step-up: settle on the prompt or the outcome, since a sign-in moments ago may still count.
  await stepUpIfAsked(approver, LOGINS.approver, approver.getByText('Approved. The regulatory scope has changed.'));
  await expect(approver.locator('[data-pending-request]')).toHaveCount(0);
}
// --- end c8-ui-soa-j10 -------------------------------------------------------------------

test.describe('register journeys @seb', () => {
  test("REG-S1: One compliance person sets applicability after confirming it", async ({ page }, testInfo) => {
    // REG-01, D-75, D-141: one person holding applicability.approve answers for the insurer,
    // which product governance spans and nobody answered in the seed, in one dialog with one
    // step. Nothing is sent before its "Set to" button; there is no request, approver or step-up.
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, SPANNING);
    const writes: string[] = [];
    page.on('request', (request) => {
      if (request.method() === 'PUT' && request.url().includes('/applicability')) writes.push(request.url());
    });
    const reason = `The insurer distributes no instruments of its own (${runMark(testInfo)}).`;
    const liv = applicabilityRow(page, LIV);
    try {
      await liv.getByRole('button', { name: /^(Decide|Change)$/ }).click();
      const form = page.getByRole('dialog', { name: `Does it apply to ${LIV}?` });
      await expect(form.getByText(/^Now: /)).toBeVisible();
      await form.getByRole('button', { name: 'Does not apply', exact: true }).click();
      await form.getByLabel('Reason').fill(reason);
      await expect(form.getByRole('button', { name: 'Set to Does not apply' })).toBeEnabled();
      await form.getByRole('button', { name: 'Cancel' }).click();
      await expect(page.getByRole('dialog')).toHaveCount(0);
      await expect(liv.getByText(reason)).toHaveCount(0);
      expect(writes).toEqual([]);

      await answer(page, LIV, 'Does not apply', reason);
      expect(writes).toHaveLength(1);
      await expect(liv.locator('[data-pill]')).toHaveText(['Does not apply']);
      await expect(liv.getByText(reason)).toBeVisible();
      await expect(page.getByText('Waiting for approval')).toHaveCount(0);
      await page.reload();
      await expect(applicabilityRow(page, LIV).getByText(reason)).toBeVisible();
    } finally {
      // The seed leaves the insurer unanswered; "Not assessed" is that answer again.
      await openObligation(page, SPANNING);
      await answer(page, LIV, 'Not assessed', `Reset after REG-S1 (${runMark(testInfo)}).`);
    }
  });

  test("REG-S3: Compliance status and its details are kept per legal entity", async ({ page, browser, apiGuard }, testInfo) => {
    // REG-02, with REG-S4's journey half: the bank and the fund company each keep their
    // own status and details, the header shows the worse and names it, a concurrent
    // save is refused and merges nothing, and "does not apply" hides no status.
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, SPANNING);
    const header = page.locator('[data-status-header]');
    const mark = runMark(testInfo);
    try {
      await expect(statusRow(page, BANK).locator('[data-pill]')).toHaveText(['Compliant']);
      await expect(statusRow(page, FONDER).locator('[data-pill]')).toHaveText(['Partly compliant']);
      await expect(header.locator('[data-pill]')).toHaveText(['Partly compliant']);
      await expect(header).toContainText(`at ${FONDER}, the weakest legal entity`);

      // Each entity keeps its own: a note on the fund company leaves the bank's row alone.
      const note = `Negative target markets set for one of the two funds (${mark}).`;
      await saveStanding(page, FONDER, { note });
      await expect(statusRow(page, FONDER).getByText(note)).toBeVisible();
      await expect(statusRow(page, BANK).getByText(note)).toHaveCount(0);

      // The worse of the two moves with the bank's own status.
      await saveStanding(page, BANK, { status: 'Gap', rationale: `Second-line sample found no target market review (${mark}).` });
      await expect(header.locator('[data-pill]')).toHaveText(['Gap']);
      await expect(header).toContainText(`at ${BANK}, the weakest legal entity`);
      await saveStanding(page, BANK, { status: 'Compliant', rationale: `Review recorded (${mark}).` });
      await expect(header).toContainText(`at ${FONDER}, the weakest legal entity`);

      // A colleague saves the fund company first: this save is refused and merges nothing.
      const dialog = await editStanding(page, FONDER, { note: `Mine (${mark}).` });
      const colleague = await secondPerson(browser, apiGuard, testInfo, LOGINS.owner);
      const theirs = `Theirs (${mark}).`;
      await openObligation(colleague, SPANNING);
      await saveStanding(colleague, FONDER, { note: theirs });
      await colleague.context().close();
      apiGuard.allow(/\/register\/entities\//, 409, 'the colleague saved the fund company first');
      await dialog.getByRole('button', { name: 'Save' }).click();
      await expect(dialog.getByText('Someone changed this entry while you were editing. Reload to see their version, then make your change again.')).toBeVisible();
      await dialog.getByRole('button', { name: 'Reload' }).click();
      await expect(statusRow(page, FONDER).getByText(theirs)).toBeVisible();

      // REG-S4: "does not apply" for the bank takes its row off the status panel and
      // deletes nothing; "applies" again brings back the status it had.
      await answer(page, BANK, 'Does not apply', `The bank stopped manufacturing (${mark}).`);
      await expect(statusRow(page, BANK)).toHaveCount(0);
      await expect(header.locator('[data-pill]')).toHaveText(['Partly compliant']);
      await answer(page, BANK, 'Applies', SPANNING_REASON);
      await expect(statusRow(page, BANK).locator('[data-pill]')).toHaveText(['Compliant']);
    } finally {
      await openObligation(page, SPANNING);
      if ((await applicabilityRow(page, BANK).locator('[data-pill]').textContent()) !== 'Applies') await answer(page, BANK, 'Applies', SPANNING_REASON);
      await saveStanding(page, BANK, { status: 'Compliant' });
      await saveStanding(page, FONDER, { note: FONDER_NOTE });
    }
  });

  // c8-ui-gaps-risk: REG-S5 and REG-S6 on the obligation page's Gaps panel,
  // each on a gap it records itself, so a re-run and the seeded gaps never meet.
  test("REG-S5: A gap has an owner, severity, target date and remediation", async ({ page }, testInfo) => {
    // REG-S5 (REG-03): the owner records a high gap on an obligation whose
    // status is Gap, sees Open and High in the negative tone with its source,
    // and starts remediation, which reads Remediating as warning. The roadmap
    // lists its target as "Our deadline" (c8-ui-home-register).
    await signInAs(page, LOGINS.owner);
    await openGapObligation(page, ESMA_INSTRUMENT, ESMA);
    const title = `The warning choice is not kept with the order (${runMark(testInfo)})`;
    await recordGap(page, { title, severity: 'High', target: seededIsoDay(60), plan: 'Store the client\'s choice with the order.' });

    const gap = gapRow(page, title);
    try {
      await expect(pill(gap, 'Open')).toHaveAttribute('data-pill', 'negative');
      await expect(pill(gap, 'High')).toHaveAttribute('data-pill', 'negative');
      await expect(gap.locator('[data-pill]')).toHaveCount(3);
      await expect(gap.getByText(OWNER, { exact: true }).first()).toBeVisible();
      await expect(gap.locator('[data-target-line]')).toHaveText(/^Target .+, in \d+ days$/);
      await expect(gap.locator('[data-gap-plan]')).toHaveText("Store the client's choice with the order.");

      await gap.getByRole('button', { name: 'Start remediation' }).click();
      await expect(gap.getByText('Remediation started.')).toBeVisible();
      await expect(pill(gap, 'Remediating')).toHaveAttribute('data-pill', 'warning');

      await page.goto('/roadmap?kind=internal');
      const target = page.locator('[data-roadmap-card^="gap_target:"]').filter({ hasText: title });
      await expect(target).toContainText(`Our deadline · Gap target date · ${OWNER}`);
      await target.click();
      const detail = page.locator('[data-roadmap-detail]');
      await expect(detail.locator('[data-pill="brand"]')).toHaveText('Our deadline');
      await detail.getByRole('link', { name: 'Open obligation' }).click();
      await expect(page.locator('[data-gaps-panel]')).toBeVisible();
    } finally {
      // On a failure too: the recorded gap leaves no open work behind, from its obligation's page.
      if ((await page.locator('[data-gaps-panel]').count()) === 0) await openGapObligation(page, ESMA_INSTRUMENT, ESMA);
      await closeGap(gap);
    }
  });

  test("REG-S6: Risk acceptance is behind four eyes with step-up", async ({ page, browser, apiGuard }, testInfo) => {
    // REG-S6 (REG-03): a compliance officer asks to accept the risk of an
    // open gap with a reason from the bank's list; the gap waits and its status
    // does not move. The officer is offered no approval of their own request
    // (the server's 409 four_eyes_violation, and the CHECK behind it, are
    // REG-S6's @integration test). A different holder of risk.accept.approve
    // approves with a fresh sign-in at Entra ID, and the gap reads Risk accepted in the
    // information tone with both names, and Reopen.
    allowStepUp(apiGuard, /\/api\/v1\/gaps\/[^/]+\/accept-risk\/approve$/);
    await signInAs(page, LOGINS.complianceOfficer);
    await openGapObligation(page, COSTS_INSTRUMENT, COSTS);
    const title = `Exchange cost is left out of the ex post report (${runMark(testInfo)})`;
    await recordGap(page, { title, severity: 'Medium', target: seededIsoDay(90), plan: 'Add the exchange cost to the yearly report.' });

    const gap = gapRow(page, title);
    await gap.getByRole('button', { name: 'Accept the risk' }).click();
    const ask = page.getByRole('dialog', { name: 'Ask to accept the risk' });
    await ask.getByLabel('Reason').selectOption({ label: 'Compensating control' });
    await ask.getByRole('button', { name: 'Ask for approval' }).click();
    await expect(gap.getByText('Asked for approval.')).toBeVisible();
    const way = gap.locator('[data-gap-way-out]');
    await expect(pill(way, 'Waiting for approval')).toHaveAttribute('data-pill', 'warning');
    await expect(pill(gap, 'Open')).toHaveAttribute('data-pill', 'negative');
    await expect(way.getByText('You asked for this, so someone else has to approve it.')).toBeVisible();
    await expect(way.getByRole('button', { name: 'Approve and confirm' })).toHaveCount(0);

    const approver = await secondPerson(browser, apiGuard, testInfo, LOGINS.approver);
    try {
      await openGapObligation(approver, COSTS_INSTRUMENT, COSTS);
      const theirs = gapRow(approver, title);
      await theirs.locator('[data-gap-toggle]').click();
      const theirWay = theirs.locator('[data-gap-way-out]');
      await expect(theirWay.getByText(new RegExp(`^${OFFICER} asks to accept the risk, `))).toBeVisible();
      await expect(theirWay.getByText('Compensating control')).toBeVisible();
      await theirWay.getByRole('button', { name: 'Approve and confirm' }).click();
      await approver.getByRole('dialog', { name: `Accept the risk of "${title}"?` }).getByRole('button', { name: 'Approve and confirm' }).click();
      // Step-up: settle on the prompt or the outcome, since a sign-in moments ago may still count.
      await stepUpIfAsked(approver, LOGINS.approver, theirs.getByText('Risk accepted.'));
      await expect(pill(theirs, 'Risk accepted')).toHaveAttribute('data-pill', 'information');
      await expect(theirWay.getByText(new RegExp(`^Risk accepted by ${APPROVER} on .+, asked by ${OFFICER}\\.$`))).toBeVisible();
      // Reopening is gaps.edit's, which the approver does not hold and the officer does.
      await expect(theirWay.getByRole('button', { name: 'Reopen' })).toHaveCount(0);
    } finally {
      await approver.context().close();
    }
    await page.reload();
    await gapRow(page, title).locator('[data-gap-toggle]').click();
    await expect(pill(gapRow(page, title), 'Risk accepted')).toHaveAttribute('data-pill', 'information');
    await expect(way.getByRole('button', { name: 'Reopen' })).toBeVisible();
  });

  // c8-ui-links-history-participants: the obligation the seed assessed twice over a year and
  // read in two versions (HistoryObligation in backend-dotnet, Seed/E2ESeed.Register.cs).
  test("REG-S7: Assessment history and \"How we read this rule\" are kept per obligation", async ({ page, apiGuard }) => {
    allowRegisterEntryPending(apiGuard);
    await signInAs(page, LOGINS.complianceOfficer);
    await openPanelObligation(page, 'obl-appropriateness');
    const panel = page.locator('[data-history-panel]');

    // The current reading, with its author and date. The month is short, and en-GB writes
    // September as "Sept", so it takes three or four letters.
    const current = panel.locator('[data-reading-current]');
    await expect(current).toHaveAttribute('data-reading-current', '2');
    await expect(current.locator('[data-reading-by]')).toHaveText(new RegExp(`^Version 2, written by ${OFFICER}, \\d{1,2} \\w{3,4} \\d{4}$`));

    // Each earlier assessment, unchanged, with who and when; newest first.
    const rows = panel.locator('[data-history] [data-assessment-id]');
    await expect(rows.first()).toContainText(OFFICER);
    await expect(rows.first()).toContainText('Second-line review');
    const older = rows.filter({ hasText: OWNER }).filter({ hasText: 'Self-assessment' });
    await expect(older).toHaveCount(1);
    await expect(older.locator('p')).not.toBeEmpty();

    // The earlier reading stays readable.
    await panel.getByRole('button', { name: 'Earlier versions (1)' }).click();
    await expect(panel.locator('[data-reading-version="1"]')).toContainText(OWNER);

    // A new version is written under If-Match and the one before stays readable.
    await panel.getByRole('button', { name: 'Write a new version' }).click();
    const editor = page.getByRole('dialog', { name: 'How we read this rule' });
    const reading = editor.getByLabel('Our reading');
    const seeded = await reading.inputValue();
    let wrote = false;
    try {
      await reading.fill(`${seeded} Structured deposits count as complex too.`);
      const saved = page.waitForResponse((r) => r.url().endsWith('/interpretation') && r.request().method() === 'PUT');
      await editor.getByRole('button', { name: 'Save version' }).click();
      const put = await saved;
      expect(put.status()).toBe(200);
      wrote = true;
      expect(put.request().headers()['if-match']).toBe('"2"');
      await expect(editor).toBeHidden();
      await expect(current).toHaveAttribute('data-reading-current', '3');
      await expect(current.locator('[data-reading-by]')).toContainText(OFFICER);
      // The earlier versions stay open, now two of them, the one just replaced among them.
      await expect(panel.getByRole('button', { name: 'Earlier versions (2)' })).toHaveAttribute('aria-expanded', 'true');
      await expect(panel.locator('[data-reading-version="2"]')).toContainText(seeded);
    } finally {
      // Nothing is overwritten, so the seeded reading comes back as the next version.
      if (wrote) {
        await panel.getByRole('button', { name: 'Write a new version' }).click();
        await editor.getByLabel('Our reading').fill(seeded);
        await editor.getByRole('button', { name: 'Save version' }).click();
        await expect(editor).toBeHidden();
      }
    }
  });

  // c8-ui-links-history-participants: the policy and the control the seed leaves unlinked for
  // this journey, picked on the client assets duty, and one item created from the dialog.
  test("REG-S8: Linked internal items carry external references", async ({ page, apiGuard, browser }, testInfo) => {
    allowRegisterEntryPending(apiGuard);
    await signInAs(page, LOGINS.complianceOfficer);
    await openPanelObligation(page, 'obl-client-assets');
    const panel = page.locator('[data-links-panel]');
    await expect(panel.locator('[data-links-empty]').or(panel.locator('[data-link-id]')).first()).toBeVisible();
    const dialog = page.getByRole('dialog', { name: /^(Link an internal item|Create and link an item)$/ });
    const linked: string[] = [];

    async function pick(reference: string, name: RegExp): Promise<string> {
      await panel.getByRole('button', { name: 'Link an item' }).click();
      await dialog.getByRole('searchbox', { name: 'Find an item' }).fill(reference);
      await dialog.getByRole('radio', { name }).click();
      const added = page.waitForResponse((r) => r.url().endsWith('/internal-links') && r.request().method() === 'POST');
      await dialog.getByRole('button', { name: 'Link' }).click();
      const response = await added;
      expect(response.status()).toBe(201);
      await expect(dialog).toBeHidden();
      return ((await response.json()) as { id: string }).id;
    }

    try {
      linked.push(await pick('POL-014', /Client asset policy/));
      linked.push(await pick('CTL-203', /Daily reconciliation/));
      // Both listed with their kind label and external reference.
      const policy = panel.locator(`[data-link-id="${linked[0]}"]`);
      await expect(policy.locator('[data-link-kind]')).toHaveText('Policy');
      await expect(policy.locator('[data-link-ref]')).toHaveText('POL-014');
      const control = panel.locator(`[data-link-id="${linked[1]}"]`);
      await expect(control.locator('[data-link-kind]')).toHaveText('Control');
      await expect(control.locator('[data-link-ref]')).toHaveText('CTL-203');

      // A second link of the same item is refused by its code.
      apiGuard.allow(/\/internal-links$/, 409, 'REG-S8 links the policy a second time on purpose');
      await panel.getByRole('button', { name: 'Link an item' }).click();
      await dialog.getByRole('searchbox', { name: 'Find an item' }).fill('POL-014');
      await dialog.getByRole('radio', { name: /Client asset policy/ }).click();
      await dialog.getByRole('button', { name: 'Link' }).click();
      await expect(dialog.getByText('That item is already linked to this obligation.')).toBeVisible();
      await dialog.getByRole('button', { name: 'Cancel' }).click();

      // An item created from the dialog: one item and one link in one call.
      const name = `Custody break log review ${Date.now()}`;
      await panel.getByRole('button', { name: 'Link an item' }).click();
      await dialog.getByRole('button', { name: 'Create a new item instead' }).click();
      await dialog.getByLabel('Kind').selectOption({ label: 'Control' });
      await dialog.getByLabel('Name').fill(name);
      await dialog.getByLabel('Your reference').fill('CTL-777');
      const created = page.waitForResponse((r) => r.url().endsWith('/internal-links') && r.request().method() === 'POST');
      await dialog.getByRole('button', { name: 'Create and link' }).click();
      const createdResponse = await created;
      expect(createdResponse.status()).toBe(201);
      const link = (await createdResponse.json()) as { id: string; internalItemId: string };
      linked.push(link.id);
      await expect(dialog).toBeHidden();
      await expect(panel.locator(`[data-link-id="${link.id}"] [data-link-ref]`)).toHaveText('CTL-777');

      // The API exposes the links, with the item each points at, so an outside GRC system can
      // read them: the page reads their first page with the register entry, as
      // `GET /internal-links` would answer it.
      const reader = await signInElsewhere(browser, testInfo.project.use.baseURL, apiGuard, LOGINS.reader);
      const readerEntry = reader.waitForResponse((r) => new URL(r.url()).pathname.endsWith('/register') && r.request().method() === 'GET');
      await openPanelObligation(reader, 'obl-client-assets');
      type Listed = { items: { id: string; externalRef: string | null; kind: { key: string }; internalItemId: string }[] };
      const listed = ((await (await readerEntry).json()) as { panels: { internalLinks: Listed } }).panels.internalLinks;
      expect(listed.items.find((row) => row.id === linked[0])).toMatchObject({ externalRef: 'POL-014', kind: { key: 'policy' } });
      expect(listed.items.find((row) => row.id === linked[1])).toMatchObject({ externalRef: 'CTL-203', kind: { key: 'control' } });
      expect(listed.items.find((row) => row.id === link.id)).toMatchObject({ internalItemId: link.internalItemId });
      // A reader sees the list and no control.
      const readerPanel = reader.locator('[data-links-panel]');
      await expect(readerPanel.locator(`[data-link-id="${linked[0]}"]`)).toBeVisible();
      await expect(readerPanel.getByRole('button', { name: 'Link an item' })).toHaveCount(0);
      await expect(readerPanel.getByRole('button', { name: 'Remove' })).toHaveCount(0);
      await reader.context().close();
    } finally {
      // Remove every link this journey made; each item stays, as a removal keeps it.
      for (const id of linked) {
        const row = panel.locator(`[data-link-id="${id}"]`);
        if ((await row.count()) === 0) continue;
        await row.getByRole('button', { name: 'Remove' }).click();
        const confirm = page.getByRole('dialog', { name: /^Remove the link to / });
        await expect(confirm.getByText('The item itself stays, with its other links.')).toBeVisible();
        await confirm.getByRole('button', { name: 'Remove link' }).click();
        await expect(row).toHaveCount(0);
      }
    }
  });

  test.fixme("REG-S9: Yearly attestation and waivers", async () => {
    // pending: REG-S9 (REG-06). Yearly attestation and waivers are not built in either edition:
    // REG-06 is "pending" in backend/apps/register/app.md, with no route and no screen.
  });

  test("REG-S23: AI drafts the reason from the licence facts alone, and the person stands behind it", async ({ page }, testInfo) => {
    // REG-01, D-143: the officer asks for a draft of the bank's reason on a duty the bank and
    // the insurer both hold (a draft rests on one company's licence facts, so a duty only one
    // company holds is offered none), sets the answer with the draft as it stood, and the AI
    // log row behind it reads confirmed in their name. The stand-in model answers with its
    // purpose and a digest of the prompt it was given. What the prompt holds and leaves out,
    // and the feature_off and draft_refused refusals, are RegisterTests.cs's (REG_S23): no
    // screen control sends them. The teardown answers the row "Not assessed", as REG-S1 does.
    await signInAs(page, LOGINS.complianceOfficer);
    const open = async (): Promise<void> => {
      await page.goto(`/inventory?group=none&instrument=${SFL}`);
      await page.locator(`[data-obligation="${ISK_STATEMENTS}"]`).click();
      await expect(page.locator(`[data-obligation="${ISK_STATEMENTS}"] [data-header-pills]`)).toBeVisible();
      await expect(page.locator('[data-applicability-panel]')).toBeVisible();
    };
    await open();
    const bank = applicabilityRow(page, BANK);
    try {
      await bank.getByRole('button', { name: /^(Decide|Change)$/ }).click();
      const form = page.getByRole('dialog', { name: `Does it apply to ${BANK}?` });
      await form.getByRole('button', { name: 'Applies', exact: true }).click();
      const drafted = page.waitForResponse((r) => r.request().method() === 'POST' && new URL(r.url()).pathname.endsWith('/applicability/reason-draft'));
      await form.getByRole('button', { name: 'Draft with AI' }).click();
      const response = await drafted;
      expect(response.status()).toBe(200);
      const draft = (await response.json()) as { text: string; generationId: string };
      expect(draft.text).toMatch(/^\[mock reason_draft\] [0-9A-F]{12}$/);
      await expect(form.getByLabel('Reason')).toHaveValue(draft.text);
      await expect(form.getByText('AI draft — check it before you set it')).toBeVisible();

      await form.getByRole('button', { name: 'Set to Applies' }).click();
      await expect(page.getByRole('dialog')).toHaveCount(0);
      await expect(page.getByText('Saved: Applies.')).toBeVisible();
      await expect(bank.getByText(draft.text)).toBeVisible();

      // The AI log holds the call as a drafted reason, confirmed in the officer's name.
      await page.goto('/admin/ai-log');
      await expect(page.getByRole('heading', { level: 1, name: 'AI log' })).toBeVisible();
      await page.getByLabel('Purpose').selectOption('reason_draft');
      const row = page.locator(`[data-ai-row][data-generation-id="${draft.generationId}"]`);
      await expect(row).toHaveAttribute('data-status', 'confirmed');
      await expect(row.getByText('Drafted reason', { exact: true })).toBeVisible();
      await row.getByRole('button', { name: 'Show what it wrote' }).click();
      await expect(row.locator('[data-ai-output]')).toContainText(draft.text);
      await expect(row.locator('[data-ai-reviewed]')).toContainText(`Confirmed by ${OFFICER}, `);
    } finally {
      await open();
      if ((await applicabilityRow(page, BANK).locator('[data-pill]').textContent()) === 'Applies') {
        await answer(page, BANK, 'Not assessed', `Reset after REG-S23 (${runMark(testInfo)}).`);
      }
    }
  });

  test("REG-S22: A compliance officer decides what a company's licences bring in, in one go", async ({ page }, testInfo) => {
    // REG-01, AC-REG1: from What applies, the insurer's SFL duties nobody has answered (the
    // ISK control statements span the bank and the insurer, and the seed answers neither
    // company's own row) are set to Applies through one dialog with the reason suggested from
    // the licence facts, by the worker's run. Each row then reads Applies in the officer's
    // name, and the obligation page shows the reason. The teardown answers each row "Not
    // assessed" again, as REG-S1 leaves its row: an answered row never reads as to decide again.
    await signInAs(page, LOGINS.complianceOfficer);
    const mark = runMark(testInfo);
    const decided: string[] = [];
    try {
      await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'What applies', exact: true }).click();
      await expect(page.getByRole('heading', { level: 1, name: 'What applies' })).toBeVisible();
      await page.getByRole('group', { name: 'Company' }).getByRole('button', { name: new RegExp(`^${LIV} \\d+ to decide$`) }).click();
      await expect(page.getByRole('group', { name: 'Company' }).getByRole('button', { name: new RegExp(`^${LIV} `) })).toHaveAttribute('aria-pressed', 'true');

      // Open the regulation unless it is the first, which opens by itself.
      const sfl = page.locator(`[data-regulation="${SFL}"]`);
      const toggle = sfl.locator('[data-slot="fold-trigger"]');
      // An answered row never reads as to decide again, so a retry after an attempt that got
      // as far as the run finds nothing here: it says so, and points at the first failure.
      const earlier =
        testInfo.retry > 0 ? `An earlier attempt of this journey already answered ${SFL_NAME} for ${LIV}, so nothing is left to decide: read the first attempt's failure, not this one.` : undefined;
      await expect(toggle, earlier).toBeVisible();
      if ((await toggle.getAttribute('aria-expanded')) === 'false') await toggle.click();
      const open = sfl.locator('[data-row][data-to-decide]');
      await expect(open.first(), earlier).toBeVisible();
      decided.push(...(await open.evaluateAll((rows) => rows.map((row) => row.getAttribute('data-row') ?? ''))));

      const decide = sfl.locator('[data-decide-regulation]');
      await expect(decide).toHaveText(`Decide ${decided.length}`);
      await decide.click();
      const dialog = page.getByRole('dialog', { name: `Does it apply to ${LIV}?` });
      await expect(dialog).toContainText(`in ${SFL_NAME}`);
      await expect(dialog.getByRole('button', { name: 'Applies', exact: true })).toHaveAttribute('aria-pressed', 'true');
      await expect(dialog.getByText('Suggested from the licence facts')).toBeVisible();
      const field = dialog.getByLabel('Reason');
      await expect(field).toHaveValue(/^Within /);
      const reason = `${await field.inputValue()} (${mark})`;
      await field.fill(reason);
      await expect(dialog.getByText('Suggested from the licence facts')).toHaveCount(0);
      await dialog.getByRole('button', { name: `Set ${decided.length} to Applies` }).click();
      await expect(page.getByRole('dialog')).toHaveCount(0);

      // The run, read until it finishes, then the decided rows in the officer's name.
      await expect(page.locator('[data-decide-run="finished"]').getByText(`${decided.length} set to Applies.`)).toBeVisible({ timeout: 30_000 });
      await page.getByRole('group', { name: 'Show' }).getByRole('button', { name: /^Decided \d+$/ }).click();
      await expect(page).toHaveURL(/[?&]state=decided(&|$)/);
      if ((await toggle.getAttribute('aria-expanded')) === 'false') await toggle.click();
      for (const id of decided) {
        const row = sfl.locator(`[data-row="${id}"]`);
        await expect(row.locator('[data-pill]')).toHaveText('Applies');
        await expect(row).toContainText(OFFICER);
        await expect(row.getByRole('checkbox')).toHaveCount(0);
      }

      // The obligation page reads the reason the run stored.
      await sfl.locator(`[data-row="${decided[0]}"]`).getByRole('link').click();
      await expect(page).toHaveURL(new RegExp(`/inventory/obligations/${decided[0]}$`));
      await expect(applicabilityRow(page, LIV).getByText(reason)).toBeVisible();
    } finally {
      for (const id of decided) {
        await page.goto(`/inventory/obligations/${id}`);
        const pillOf = applicabilityRow(page, LIV).locator('[data-pill]');
        await expect(pillOf).toBeVisible();
        if ((await pillOf.textContent()) === 'Applies') await answer(page, LIV, 'Not assessed', `Reset after REG-S22 (${mark}).`);
      }
    }
  });
});

// PRD 0.3: a legal entity follows a standard and lists its units (REG-01,
// REG-08, J-10). Each stays test.fixme until the task in
// docs/plans/briefs/FEATURES_0_3_TASKS.md that builds it lands.
test.describe('standards per legal entity @seb', () => {
  // Every journey here answers for Example Bank AB on the one seeded standard, and REG-S12
  // takes that answer back, so they run in order in one worker (c8-ui-soa-j10). They reach
  // the standard through the outside view, and REG-S15 and J-10 put it in the organisation's
  // scope, so each takes its turn with the scope's other journeys (support/tenant-scope.ts).
  test.describe.configure({ mode: 'default' });
  test.beforeEach(lockTenantAScope);
  test.afterEach(unlockTenantAScope);

  test("REG-S12: A legal entity follows a standard when its applicability is set to \"Applies\"", async ({ page }, testInfo) => {
    // REG-01, REG-02, D-42: the conformance duty offers every legal entity before any row
    // exists; the bank follows the standard ("Applies", "Certified"), the insurer does
    // not, and the header reads the worst of the entities it applies to.
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, STANDARD, true);
    const mark = runMark(testInfo);
    try {
      await expect(page.locator('[data-applicability-panel] [data-position-entity] > h3')).toHaveText([BANK, FONDER, LIV]);
      await answer(page, BANK, 'Applies', 'Certified');
      await answer(page, LIV, 'Does not apply', `The insurer is outside the certificate's scope (${mark}).`);

      const bank = applicabilityRow(page, BANK);
      await expect(bank.locator('[data-pill]')).toHaveText(['Applies']);
      await expect(bank.getByText('Certified', { exact: true })).toBeVisible();
      await expect(bank.getByText(/^Set by /)).toBeVisible();
      await expect(applicabilityRow(page, LIV).locator('[data-pill]')).toHaveText(['Does not apply']);
      await expect(applicabilityRow(page, FONDER).locator('[data-pill]')).toHaveText(['Not assessed']);

      // The bank alone follows it, so its status is the header's.
      const status = await statusRow(page, BANK).locator('[data-pill]').textContent();
      await expect(page.locator('[data-status-header] [data-pill]')).toHaveText([status ?? '']);
      await expect(statusRow(page, LIV)).toHaveCount(0);
    } finally {
      await openObligation(page, STANDARD, true);
      for (const entity of [BANK, LIV]) {
        if ((await applicabilityRow(page, entity).locator('[data-pill]').textContent()) !== 'Not assessed') {
          await answer(page, entity, 'Not assessed', `Reset after REG-S12 (${mark}).`);
        }
      }
    }
  });

  test("REG-S13: A tenant lists its clauses and controls as units in its own words", async ({ page }, testInfo) => {
    // REG-08: only a legal entity that follows the standard is offered, the form asks for
    // the bank's own words, the dry run stores nothing and names each refused line, and a
    // unit with no history is renamed or removed. The audit event per unit, the 422s for an
    // entity that does not follow the standard and a duty that is not one, and the 409 on a
    // unit with history are proved by the backend's REG-S13 test.
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, STANDARD, true);
    const mark = runMark(testInfo);
    const prefix = unitPrefix(testInfo);
    try {
      await bankFollowsTheStandard(page);
      const panel = unitsPanel(page);
      await expect(panel.getByLabel('Legal entity').locator('option')).toHaveText([BANK]);
      // The insurer said it does not follow the standard: named in the hint, never offered.
      await expect(panel.getByText(new RegExp(`Not listed: .*${LIV}`))).toBeVisible();

      // The form has two fields, both the bank's own, and no field for the standard's text.
      await panel.getByRole('button', { name: 'Add a unit' }).click();
      const form = page.getByRole('dialog', { name: `Add a unit for ${BANK}` });
      await expect(form.getByRole('textbox')).toHaveCount(2);
      await expect(form.getByText("In your own words, as your own list has it. Do not copy the standard's text.")).toBeVisible();
      await form.getByRole('button', { name: 'Cancel' }).click();

      // Twelve lines, one repeated and one too long: the dry run says so and stores nothing.
      const lines = Array.from({ length: 12 }, (_, index) => `${prefix}-${String(index + 1).padStart(2, '0')}\tOur own control ${index + 1}`);
      const dry = await pasteUnits(page, [...lines, lines[0] ?? '', `${prefix}-99\t${'An invented title far too long '.repeat(10)}`]);
      await expect(dry.getByRole('heading', { name: '12 units to create' })).toBeVisible();
      await expect(dry.getByRole('heading', { name: '2 lines refused and left out' })).toBeVisible();
      await expect(dry.getByText('An earlier line already uses this reference.')).toBeVisible();
      await expect(dry.getByText('The title is too long.')).toBeVisible();
      await expect(unitRow(page, `${prefix}-01`)).toHaveCount(0);
      await dry.getByRole('button', { name: 'Create 12 units' }).click();
      await expect(page.getByRole('dialog')).toHaveCount(0);
      await expect(panel.getByText('12 units created.')).toBeVisible();
      await expect(unitRow(page, `${prefix}-12`)).toBeVisible();

      // A unit with no history yet: renamed with its version, then another removed.
      const renamed = unitRow(page, `${prefix}-12`);
      await renamed.getByRole('button', { name: 'Rename' }).click();
      const rename = page.getByRole('dialog', { name: `Rename ${prefix}-12` });
      await rename.getByLabel('Your title').fill(`Our own control 12, reworded (${mark})`);
      await rename.getByRole('button', { name: 'Save' }).click();
      await expect(page.getByRole('dialog')).toHaveCount(0);
      await expect(renamed.getByRole('heading', { name: `Our own control 12, reworded (${mark})` })).toBeVisible();

      await unitRow(page, `${prefix}-11`).getByRole('button', { name: 'Remove' }).click();
      await page.getByRole('dialog', { name: `Remove ${prefix}-11?` }).getByRole('button', { name: 'Remove' }).click();
      await expect(page.getByRole('dialog')).toHaveCount(0);
      await expect(unitRow(page, `${prefix}-11`)).toHaveCount(0);
      await expect(unitRow(page, `${prefix}-10`)).toBeVisible();
    } finally {
      await bankLeavesTheStandard(page, mark);
    }
  });

  test("REG-S14: Unit decisions are set from the paste in one confirmed call", async ({ page }, testInfo) => {
    // REG-01, REG-08, AC-REG1: a paste that carries decisions lists them all in one
    // dialog, stores nothing before its confirmation, and then stores the units and every
    // decision in one call, each in the officer's name with its reason. The cap above which
    // nothing is stored is proved by the backend's REG-S14 test.
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, STANDARD, true);
    const mark = runMark(testInfo);
    const prefix = unitPrefix(testInfo);
    const writes = unitWrites(page);
    try {
      await bankFollowsTheStandard(page);
      const decisions = [
        { reference: `${prefix}-01`, title: 'Our board approves the security policy', word: 'applies', pill: 'Applies', reason: 'The board owns it' },
        { reference: `${prefix}-02`, title: 'Our clean desk rule in the branches', word: 'does not apply', pill: 'Does not apply', reason: 'We have no branches' },
        { reference: `${prefix}-03`, title: 'Our yearly restore test of backups', word: 'applies', pill: 'Applies', reason: 'Our certificate covers it' },
      ];
      const dry = await pasteUnits(page, decisions.map((unit) => [unit.reference, unit.title, unit.word, unit.reason].join('\t')));
      await dry.getByRole('button', { name: 'Create 3 units' }).click();

      const confirm = page.getByRole('dialog', { name: `Set 3 decisions for ${BANK}?` });
      for (const unit of decisions) await expect(confirm.getByText(unit.reason)).toBeVisible();
      expect(writes.commits).toEqual([]);
      await confirm.getByRole('button', { name: 'Set 3 decisions' }).click();
      await expect(page.getByRole('dialog')).toHaveCount(0);
      await expect(unitsPanel(page).getByText('3 units created.')).toBeVisible();
      expect(writes.commits).toHaveLength(1);
      expect(writes.decisionCalls).toEqual([]);

      // Each unit carries its own decision, reason and who set it, and is fixed from now on.
      for (const unit of decisions) {
        const row = unitRow(page, unit.reference);
        await expect(row.locator('[data-pill]').first()).toHaveText(unit.pill);
        await expect(row.getByText(unit.reason, { exact: true })).toBeVisible();
        await expect(row.getByText(`Set by ${OFFICER}`)).toBeVisible();
        await expect(row.getByText('Reference and title are fixed: this unit has history.')).toBeVisible();
      }
      await expect(page.getByText('Waiting for approval')).toHaveCount(0);
    } finally {
      await bankLeavesTheStandard(page, mark);
    }
  });

  test("REG-S15: The register filtered by standard and entity is the Statement of Applicability", async ({ page, browser, apiGuard }, testInfo) => {
    // REG-08: the statement of one entity shows each unit's reference, the bank's title,
    // its decision, reason, status, who set it and when, and its history; the conformance
    // row keeps the status assessed on the obligation. Today's count of the standard as one
    // obligation is proved by the backend's REG-S15 test.
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, STANDARD, true);
    const mark = runMark(testInfo);
    const prefix = unitPrefix(testInfo);
    // The statement is read only for a standard inside the regulatory scope (a standard
    // outside it answers 404), so the organisation follows it for this run, as WAT-S10 does:
    // asked for by the officer and approved by a second person.
    const scope = await followStandard(page, browser, apiGuard, testInfo);
    try {
      await scope.follow();
      await openObligation(page, STANDARD);
      await bankFollowsTheStandard(page);
      const dry = await pasteUnits(page, [`${prefix}-01\tOur access reviews every quarter\tapplies\tPayments staff change often`, `${prefix}-02\tOur branch alarm checks\tdoes not apply\tWe have no branches`]);
      await dry.getByRole('button', { name: 'Create 2 units' }).click();
      await page.getByRole('dialog', { name: `Set 2 decisions for ${BANK}?` }).getByRole('button', { name: 'Set 2 decisions' }).click();
      await expect(page.getByRole('dialog')).toHaveCount(0);

      const soa = await openStatement(page);
      const conformance = soa.locator('[data-soa-conformance]');
      await expect(conformance.getByRole('heading', { name: `Conformance for ${BANK}` })).toBeVisible();
      await expect(conformance.locator('[data-pill]').first()).toHaveText('Applies');
      await expect(conformance.getByText(CERTIFIED, { exact: true })).toBeVisible();
      // Its own assessed status, as the status panel holds it: never computed from the units.
      const own = (await statusRow(page, BANK).locator('[data-pill]').textContent()) ?? '';
      await expect(conformance.locator('[data-pill]').nth(1)).toHaveText(own);
      await expect(conformance.getByText('This is the status assessed on the obligation for the entity. The units below do not change it.')).toBeVisible();

      const decided = soa.locator(`[data-soa-unit="${prefix}-01"]`);
      await expect(decided).toContainText('Our access reviews every quarter');
      await expect(decided.locator('[data-pill]').first()).toHaveText('Applies');
      // Its status pill beside its applicability (the history's pills sit folded away).
      await expect(decided.locator('[data-pill]').nth(1)).toBeVisible();
      await expect(decided).toContainText('Payments staff change often');
      await expect(decided).toContainText(OFFICER);
      await expect(decided.getByText(seededDateText(0), { exact: true })).toBeVisible();
      await expect(soa.locator(`[data-soa-unit="${prefix}-02"] [data-pill]`).first()).toHaveText('Does not apply');

      // The unit's history: its one decision, with who and when.
      const history = decided.locator('[data-soa-history]');
      await history.getByText('1 decision', { exact: true }).click();
      await expect(history.getByRole('listitem')).toHaveCount(1);
      await expect(history.getByRole('listitem')).toContainText('Payments staff change often');
      await expect(history.getByText(`Set by ${OFFICER}, ${seededDateText(0)}`)).toBeVisible();
    } finally {
      try {
        await bankLeavesTheStandard(page, mark);
      } finally {
        await scope.restore();
      }
    }
  });

  test("REG-S16 J-10 @smoke: a legal entity follows a standard from regulatory scope to Statement of Applicability", async ({ page, browser, apiGuard }, testInfo) => {
    // J-10 (FP-02, TEN-02, REG-01, REG-08): the standard enters the regulatory scope with
    // four eyes and a fresh sign-in, the bank records its certificate, follows the standard, lists
    // three units with their decisions in one confirmed call, reads them in its Statement of
    // Applicability, and sees the certificate's next audit on the roadmap as its own deadline.
    // Like FP-S16 it changes the organisation's scope, and it takes every step back afterwards.
    // Two people, two scope changes and eight screens: three times the default timeout.
    test.slow();
    allowStepUp(apiGuard, /\/footprint\/requests\/[^/]+\/approve$/);
    await signInAs(page, LOGINS.complianceOfficer);
    const approver = await secondPerson(browser, apiGuard, testInfo, LOGINS.approver);
    const mark = runMark(testInfo);
    const prefix = unitPrefix(testInfo);
    const number = `EC-J10-${Date.now()}-${testInfo.retry}`;
    const nextAudit = seededIsoDay(47);
    const writes = unitWrites(page);
    try {
      // 1. The officer adds the standard to the regulatory scope; the approver approves with a fresh sign-in.
      await officerStartsClean(page);
      await expect(standardTerm(page)).toHaveCount(0);
      await page.getByRole('button', { name: 'Propose a change' }).click();
      await page.locator('[data-dimension="standard"]').getByRole('checkbox', { name: /^ISO\/IEC 27001$/ }).check();
      await sendDraft(page, 'Your change: Add ISO/IEC 27001');
      await approveWithStepUp(approver);
      await page.goto('/admin/footprint');
      await expect(standardTerm(page)).toHaveText(/^ISO\/IEC 27001 In our scope$/);

      // 2. The officer records the certificate on Example Bank AB, with its next audit.
      await page.goto('/admin/licences');
      const licences = page.locator(`[data-licences-of="${BANK}"]`);
      await licences.getByRole('button', { name: `Add a licence or certificate to ${BANK}` }).click();
      const dialog = page.getByRole('dialog', { name: `Add a licence or certificate to ${BANK}` });
      await dialog.getByLabel('Kind').selectOption('certificate');
      await dialog.getByLabel('Type').selectOption('iso_iec_27001');
      await dialog.getByLabel('Issuer').fill('Example Certification AB');
      await dialog.getByLabel('Certificate number').fill(number);
      await dialog.getByLabel('Scope statement').fill('The information security management system for the bank');
      await dialog.getByLabel('Issued').fill(seededIsoDay(-200));
      await dialog.getByLabel('Valid until').fill(seededIsoDay(900));
      await dialog.getByLabel('Next audit').fill(nextAudit);
      await dialog.getByLabel('Owner').selectOption({ label: OFFICER });
      await dialog.getByRole('button', { name: 'Save' }).click();
      await expect(dialog).toBeHidden();
      await expect(licences.locator('[data-licence]').filter({ hasText: number })).toBeVisible();

      // 3. Now inside the scope, the officer sets "Applies" for the bank, confirming it.
      await openObligation(page, STANDARD);
      await expect(page.locator(`[data-obligation="${STANDARD}"]`)).not.toHaveAttribute('data-outside-footprint');
      await answer(page, BANK, 'Applies', CERTIFIED);

      // 4. Three invented units with their decisions, confirmed in one call.
      const units = [
        { reference: `${prefix}-01`, title: 'Our security policy has an owner', word: 'applies', reason: 'Certified scope' },
        { reference: `${prefix}-02`, title: 'Our branch safes are checked', word: 'does not apply', reason: 'We have no branches' },
        { reference: `${prefix}-03`, title: 'Our suppliers sign a security annex', word: 'applies', reason: 'Certified scope' },
      ];
      const dry = await pasteUnits(page, units.map((unit) => [unit.reference, unit.title, unit.word, unit.reason].join('\t')));
      await dry.getByRole('button', { name: 'Create 3 units' }).click();
      await page.getByRole('dialog', { name: `Set 3 decisions for ${BANK}?` }).getByRole('button', { name: 'Set 3 decisions' }).click();
      await expect(page.getByRole('dialog')).toHaveCount(0);
      expect(writes.commits).toHaveLength(1);
      expect(writes.decisionCalls).toEqual([]);

      // 5. The register filtered by the standard and the bank shows the three decisions.
      const soa = await openStatement(page);
      await expect(soa.locator('[data-soa-conformance]').getByText(CERTIFIED, { exact: true })).toBeVisible();
      for (const [unit, pill] of [[units[0], 'Applies'], [units[1], 'Does not apply'], [units[2], 'Applies']] as const) {
        const row = soa.locator(`[data-soa-unit="${unit?.reference ?? ''}"]`);
        await expect(row.locator('[data-pill]').first()).toHaveText(pill);
        await expect(row).toContainText(unit?.reason ?? '');
        await expect(row).toContainText(OFFICER);
      }

      // 6. The roadmap shows the certificate's next audit as our own deadline.
      await page.goto('/roadmap?kind=internal');
      const audit = page.locator('[data-roadmap-card^="certificate_audit:"]').filter({ hasText: seededDateText(47) });
      await expect(audit.first()).toBeVisible();
      await expect(audit.first()).toContainText('Our deadline');
    } finally {
      // Every step back, on failure too: the certificate withdrawn, the answer taken back,
      // and the standard out of the scope through the same door.
      await page.goto('/admin/licences');
      const certificate = page.locator(`[data-licences-of="${BANK}"] [data-licence]`).filter({ hasText: number });
      await expect(page.locator(`[data-licences-of="${BANK}"] [data-licence]`).first()).toBeVisible();
      if ((await certificate.count()) > 0) {
        await certificate.getByRole('button', { name: /^Edit / }).click();
        const edit = page.getByRole('dialog');
        await edit.getByLabel('Withdrawn').fill(seededIsoDay(0));
        await edit.getByRole('button', { name: 'Save' }).click();
        await expect(edit).toBeHidden();
      }
      await bankLeavesTheStandard(page, mark);
      await officerStartsClean(page);
      if ((await standardTerm(page).count()) > 0) {
        await page.getByRole('button', { name: 'Propose a change' }).click();
        await page.locator('[data-dimension="standard"]').getByRole('checkbox', { name: /^ISO\/IEC 27001$/ }).uncheck();
        await sendDraft(page, 'Your change: Remove ISO/IEC 27001');
        await approveWithStepUp(approver);
      }
      await approver.context().close();
    }
  });
});
