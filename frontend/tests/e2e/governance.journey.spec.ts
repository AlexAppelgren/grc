import type { Page } from '@playwright/test';

import { destinations, type Destination } from '@/shared/navigation/registry';

import { allowAgentAccessStepUps, allowEntryReach, openEntry, registerEntry, registerEntryIdentity, revokeEntry } from './support/agent-access-screens';
import { expect, test } from './support/api-guard';
import { adminSection, allowStepUp, BACKEND_URL, LOGINS, openAdminSection, type Person, restrictedScreen, signInAs, signOut, stepUp, stepUpIfAsked } from './support/sign-in';
import { approveQueueProposal } from './support/watch';

// governance: the @e2e scenarios from backend/apps/governance/app.md, on the SEB edition's
// stack. A sensitive action is confirmed by signing in again with Entra ID, and an agent of
// ours reads with the identity its platform gave it, so no journey here makes a key.
//
// ADM-S4 reads the console from the registry (src/shared/navigation/registry.ts),
// never from a list written here, so a console destination a later change adds
// joins the role matrix with no edit to this file.

const CONSOLE_DESTINATIONS: readonly Destination[] = destinations.filter((d) => d.surface === 'console');

/** The grant the Restricted screen names, in plain words (humanisePermission, require-permission.tsx). */
function missingGrant(destination: Destination): string {
  return (destination.anyOfPermissions[0] ?? '').replace(/[._]/g, ' ');
}

/**
 * Signs the login in, then walks every console destination the registry holds:
 * the ones in their rail must open, the rest must refuse by address. Returns
 * the ids of the ones they hold, so the journey can prove the two platform
 * roles divide the console between them.
 */
async function consoleDestinationsOf(page: Page, login: Person): Promise<string[]> {
  await signInAs(page, login);
  await page.goto('/console');
  const nav = page.getByRole('navigation', { name: 'Main' });
  // The landing sends each person on to their first destination: settle there
  // before reading the rail.
  await expect(page).not.toHaveURL(/\/console$/);
  // By address, not by label: the registry is the only list, and a spec that
  // read the catalog could not run under Playwright's JSON-free loader.
  const link = (destination: Destination) => nav.locator(`a[href="${destination.href}"]`);

  const mine: Destination[] = [];
  const theirs: Destination[] = [];
  for (const destination of CONSOLE_DESTINATIONS) {
    ((await link(destination).count()) > 0 ? mine : theirs).push(destination);
  }
  expect(mine.length, `${login} holds no console destination`).toBeGreaterThan(0);

  for (const destination of mine) {
    await link(destination).click();
    await expect(page).toHaveURL(new RegExp(`${destination.href}$`));
    await expect(page.getByRole('heading', { level: 1 }).first()).toBeVisible();
    await expect(restrictedScreen(page)).toHaveCount(0);
  }

  for (const destination of theirs) {
    await page.goto(destination.href);
    // The client gate refuses before any request is made, so the API guard
    // sees no 403 here; the server's own refusal is ADM-S4's integration half.
    await expect(restrictedScreen(page)).toBeVisible();
    await expect(restrictedScreen(page)).toContainText(missingGrant(destination));
    await expect(link(destination)).toHaveCount(0);
  }
  return mine.map((destination) => destination.id);
}

/** "Reported problems" sits folded with its count under "Source and changes"; this opens it. */
async function openReportedProblems(page: Page): Promise<void> {
  const fold = page.getByRole('button', { name: /^Reported problems/ });
  await expect(fold).toHaveAttribute('aria-expanded', 'false');
  await fold.click();
  await expect(page.locator('[data-problem-reports]')).toBeVisible();
}

/** The research payment obligation's card, reached from the inventory filtered to its instrument. */
async function openResearchObligation(page: Page): Promise<void> {
  await page.goto('/inventory?group=none&instrument=fffs-2017-2');
  await expect(page.locator('[data-obligation-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
  await page.locator('[data-obligation="obl-research-payments"]').click();
  await expect(page.locator('[data-obligation="obl-research-payments"] [data-header-pills]')).toBeVisible();
}

/** The audit log, opened from Admin's tab bar the way a person opens it. */
async function openAuditLog(page: Page): Promise<void> {
  await page.goto('/admin');
  await openAdminSection(page, 'admin-audit-log');
  await expect(page).toHaveURL(/\/admin\/audit-log$/);
  await expect(page.getByRole('heading', { level: 1, name: 'Audit log' })).toBeVisible();
}

test.describe('governance journeys @seb', () => {
  test("AUD-S3: The audit log screen shows who did what, with before and after", async ({ page, apiGuard }, testInfo) => {
    // AUD-01. The record changed with a step-up is a role: creating one is the shortest
    // sensitive action an administrator has. A reader then reads the log, because
    // audit.read is in every system role and the log is the organisation's, not the actor's.
    allowStepUp(apiGuard, /\/tenant\/roles$/);
    // A role's key is never used twice, a retired one included, so each run names its own.
    const run = `${Date.now().toString(36)}-${testInfo.retry}`;
    const key = `audit-evidence-${run}`;
    const label = `Audit evidence ${run}`;
    await signInAs(page, LOGINS.admin, '/admin/roles');
    await page.getByRole('button', { name: 'Create a role' }).click();
    const form = page.locator('[data-role-form]');
    await form.getByLabel('Key', { exact: true }).fill(key);
    await form.getByLabel('Label (English)').fill(label);
    await form.locator('label', { hasText: /^cases read/ }).getByRole('checkbox').check();
    await form.getByRole('button', { name: 'Create role' }).click();
    await stepUp(page, LOGINS.admin);
    const role = page.locator(`[data-role-key="${key}"]`);
    await expect(role).toBeVisible();

    try {
      // A reader holds audit.read and nothing else of Admin's guarded sections.
      await signOut(page);
      await signInAs(page, LOGINS.reader, '/admin');
      await expect(adminSection(page, 'admin-organisation')).toBeVisible();
      await expect(adminSection(page, 'admin-audit-log')).toBeVisible();
      for (const section of ['admin-members', 'admin-roles', 'admin-vocabularies', 'admin-footprint', 'admin-security', 'admin-security-log']) {
        await expect(adminSection(page, section)).toHaveCount(0);
      }
      await openAuditLog(page);

      // Filter to the kind, then find the event this run wrote.
      await page.getByLabel('Record kind').selectOption('tenant_role');
      const event = page.locator('[data-audit-row][data-action="role.created"]', { hasText: label });
      await expect(event).toBeVisible();
      await expect(event).toHaveAttribute('data-subject-type', 'tenant_role');
      const roleId = (await event.getAttribute('data-subject-id')) ?? '';
      expect(roleId).not.toBe('');
      await expect(event).toContainText(`By ${LOGINS.admin.name}`);
      await expect(event).toContainText('role created');
      await expect(event.locator('time')).toHaveAttribute('datetime', /^\d{4}-\d{2}-\d{2}T/);
      // Before and after are the snapshot's own fields, as data.
      await expect(event.locator('[data-audit-diff] [data-field="permissions"] [data-after]')).toContainText('cases.read');
      await expect(event.locator('[data-audit-diff] [data-field="permissions"] [data-before]')).toHaveText('Not set');
      await expect(event.locator('[data-audit-diff] [data-field="key"] [data-after]')).toHaveText(key);
      // The marker of a step-up: this action was completed by signing in again.
      await expect(event.getByText('Confirmed by signing in again')).toBeVisible();

      // Filtering to that record leaves the log showing it and nothing else.
      await event.locator('[data-only-record]').click();
      await expect(page.getByRole('button', { name: `Record: ${label} ✕` })).toBeVisible();
      await expect(event).toBeVisible();
      await expect(page.locator(`[data-audit-row]:not([data-subject-id="${roleId}"])`)).toHaveCount(0);
    } finally {
      // Teardown that runs on failure too: the role is retired, so the seed's roles are
      // the ones a member can be given.
      await signOut(page);
      await signInAs(page, LOGINS.admin, '/admin/roles');
      await expect(role).toBeVisible();
      await role.getByRole('button', { name: 'Retire' }).click();
      await role.getByRole('button', { name: 'Retire' }).click();
      await expect(role).toHaveCount(0);
    }
  });

  test('AUD-S10 the audit log filter offers the kinds of record this edition writes, and a kind shows only its own rows', async ({ page }) => {
    await signInAs(page, LOGINS.reader);
    await openAuditLog(page);
    const kind = page.getByLabel('Record kind');
    // What the edition has: a role, a member, an agent's identity, a session, a background event.
    for (const [value, name] of [
      ['tenant_role', 'Role'],
      ['membership', 'Member'],
      ['machine_principal', 'Agent identity'],
      ['user_session', 'Session'],
      ['outbox_event', 'Background event'],
      ['org_unit', 'Legal entity or department'],
    ] as const) {
      await expect(kind.locator(`option[value="${value}"]`)).toHaveText(name);
    }
    // What it does not have is not offered: a key, a passkey, an invitation, support access.
    for (const gone of ['api_key', 'passkey', 'invitation', 'support_access', 'support_grant', 'webhook']) {
      await expect(kind.locator(`option[value="${gone}"]`)).toHaveCount(0);
    }

    // Unfiltered, the log mixes kinds; filtered to one, every row is of that kind.
    const rows = page.locator('[data-audit-row]');
    await expect(rows.first()).toBeVisible();
    await kind.selectOption('org_unit');
    const ofKind = page.locator('[data-audit-row][data-subject-type="org_unit"]');
    await expect(ofKind.first()).toBeVisible();
    await expect(page.locator('[data-audit-row]:not([data-subject-type="org_unit"])')).toHaveCount(0);
    await expect(ofKind.first().locator('[data-pill]').first()).toHaveText('Legal entity or department');
    // The seeded legal entities and departments are among them.
    await expect(ofKind.filter({ hasText: 'Example Bank AB' }).first()).toBeVisible();

    // Clearing the filters brings the other kinds back.
    await page.getByRole('button', { name: 'Clear the filters' }).click();
    await expect(kind).toHaveValue('');
    await expect(page.locator('[data-audit-row]:not([data-subject-type="org_unit"])').first()).toBeVisible();
  });

  test("AUD-S4: Every model output is logged with its review state", async ({ page }, testInfo) => {
    // AUD-02: a reader asks, marks the answer wrong with a reason, and an approver, who
    // holds ai_log.read, finds that answer in the AI log with the verdict and the reason,
    // still labelled AI because nobody confirmed it. The answer this run wrote is pinned
    // by the id its feedback was posted to, never by a count. The review state of a
    // So what? draft is the .NET tests' half.
    const reason = `AUD-S4 misses the exemption ${Date.now().toString(36)}-${testInfo.retry}`;

    await signInAs(page, LOGINS.reader, '/ask');
    await page.getByRole('searchbox', { name: 'Question' }).fill('Is research from third parties paid from a research payment account or jointly with execution under the conditions set out in the rules?');
    await page.getByRole('button', { name: 'Ask', exact: true }).click();
    const answer = page.locator('[data-ask-answer="done"]');
    await expect(answer).toBeVisible();
    await answer.getByRole('button', { name: 'Wrong', exact: true }).click();
    await answer.getByLabel('What is wrong?').fill(reason);
    const rated = page.waitForResponse((r) => /\/api\/v1\/answers\/[^/]+\/feedback$/.test(r.url()) && r.request().method() === 'POST' && r.ok());
    await answer.getByRole('button', { name: 'Send', exact: true }).click();
    const answerId = /\/answers\/([^/]+)\/feedback$/.exec((await rated).url())?.[1] ?? '';
    expect(answerId).not.toBe('');
    await expect(answer.getByText('Thank you. Your feedback is logged with the answer.')).toBeVisible();

    // A reader holds no ai_log.read: Admin does not offer the AI log.
    await page.goto('/admin');
    await expect(adminSection(page, 'admin-audit-log')).toBeVisible();
    await expect(adminSection(page, 'admin-ai-log')).toHaveCount(0);

    await signOut(page);
    await signInAs(page, LOGINS.approver, '/admin');
    await openAdminSection(page, 'admin-ai-log');
    await expect(page).toHaveURL(/\/admin\/ai-log$/);
    await expect(page.getByRole('heading', { level: 1, name: 'AI log' })).toBeVisible();

    await page.getByLabel('Purpose').selectOption('answer');
    await page.getByLabel('Review').selectOption('draft');
    const row = page.locator(`[data-ai-row][data-generation-id="${answerId}"]`);
    await expect(row).toBeVisible();
    await expect(row).toHaveAttribute('data-purpose', 'answer');
    await expect(row).toHaveAttribute('data-status', 'draft');
    await expect(row).toHaveAttribute('data-feedback', 'wrong');
    await expect(row.getByText('Ask answer', { exact: true })).toBeVisible();
    await expect(row.getByText('Not yet reviewed', { exact: true })).toBeVisible();
    await expect(row.getByText('Marked wrong', { exact: true })).toBeVisible();
    await expect(row.locator('time')).toHaveAttribute('datetime', /^\d{4}-\d{2}-\d{2}T/);

    await row.getByRole('button', { name: 'Show what it wrote' }).click();
    const output = row.locator('[data-ai-output]');
    await expect(output.getByText('Written by AI. No person has confirmed it.')).toBeVisible();
    await expect(output.locator('[data-feedback-note]')).toHaveText(`Reason given: ${reason}`);
    await expect(output.getByRole('list', { name: 'Sources' }).getByRole('link').first()).toBeVisible();
  });

  test("AUD-S5: A problem report stays inside the bank that filed it", async ({ page, request }, testInfo) => {
    // As the edition reads it: a reader files a report through the obligation card; the
    // compliance officer, who holds proposals.create, reads it on the same card and closes
    // it with a note; the reader sees it closed. The report is this run's own, pinned by
    // id, so the seeded open report and earlier runs' closed ones never decide an
    // assertion. There is one organisation, so nobody outside it exists to be refused; the
    // report's words kept out of every log, outbox payload and model are the .NET tests'.
    const words = `The summary names only the institution's own resources (AUD-S5 ${testInfo.workerIndex}-${Date.now()}).`;
    const note = 'Version 2 names a research payment account as well; the watch has it.';

    await signInAs(page, LOGINS.reader);
    await openResearchObligation(page);
    const obligationUrl = new URL(page.url()).pathname;
    const provenance = page.locator('[data-provenance-panel]');
    await provenance.getByRole('button', { name: 'This looks wrong' }).click();
    const dialog = page.getByRole('dialog', { name: 'What looks wrong?' });
    // The dialog says who reads it: the organisation, and nobody outside it.
    await expect(dialog.getByText('Colleagues in your organisation read this and take it up. It reaches nobody outside your organisation.')).toBeVisible();
    await dialog.getByLabel('What you see').fill(words);
    const filed = page.waitForResponse((r) => /\/api\/v1\/problem-reports$/.test(r.url()) && r.request().method() === 'POST' && r.ok());
    await dialog.getByRole('button', { name: 'Send report' }).click();
    const { id: reportId } = (await (await filed).json()) as { id: string };
    await dialog.getByRole('button', { name: 'Done' }).click();

    // The reader's own report joins the record's section at once, open, and the section
    // says a close never changes the library: the watch corrects it.
    await openReportedProblems(page);
    const section = page.locator('[data-problem-reports]');
    const mine = section.locator(`[data-report-id="${reportId}"]`);
    await expect(mine).toHaveAttribute('data-report-status', 'open');
    await expect(mine).toContainText(words);
    await expect(section.getByText('Reports stay inside your organisation. Closing one does not change the library: when a record is wrong, the watch re-checks it against its source and proposes the correction.')).toBeVisible();
    await signOut(page);

    // The compliance officer holds proposals.create: every report on this record, with
    // who filed it, and the close.
    await signInAs(page, LOGINS.complianceOfficer, obligationUrl);
    await openReportedProblems(page);
    const theirs = page.locator(`[data-problem-reports] [data-report-id="${reportId}"]`);
    await expect(theirs).toContainText(words);
    await expect(theirs).toContainText(`Reported by ${LOGINS.reader.name}`);
    await expect(theirs.getByText('Open', { exact: true })).toBeVisible();
    await theirs.getByRole('button', { name: 'Close report' }).click();
    const close = page.getByRole('dialog', { name: 'Close this report' });
    await expect(close.getByRole('button', { name: 'Close report' })).toBeDisabled();
    await close.getByLabel('Outcome').selectOption('answered');
    await close.getByLabel('Note for the reporter').fill(note);
    await close.getByRole('button', { name: 'Close report' }).click();
    await expect(close).toBeHidden();
    await expect(theirs).toHaveAttribute('data-report-status', 'answered');
    await expect(theirs.locator('[data-report-note]')).toHaveText(note);
    await expect(theirs).toContainText(`Closed by ${LOGINS.complianceOfficer.name}`);
    await expect(theirs.getByRole('button', { name: 'Close report' })).toHaveCount(0);
    await signOut(page);

    // The reader sees their report closed, with the note and who closed it.
    await signInAs(page, LOGINS.reader, obligationUrl);
    await openReportedProblems(page);
    const closed = page.locator(`[data-problem-reports] [data-report-id="${reportId}"]`);
    await expect(closed).toHaveAttribute('data-report-status', 'answered');
    await expect(closed.getByText('Answered', { exact: true })).toBeVisible();
    await expect(closed.locator('[data-report-note]')).toHaveText(note);
    await expect(closed).toContainText(`Closed by ${LOGINS.complianceOfficer.name}`);

    // The console has no surface for a report and no console route serves one. Asked of
    // the API directly, so it cannot come back unnoticed; the request fixture is used on
    // purpose, because these 404s are the point of the assertion.
    expect(CONSOLE_DESTINATIONS.map((d) => d.id)).not.toContain('console-problem-reports');
    for (const path of ['/api/v1/console/problem-reports', '/api/v1/console/reports']) {
      expect((await request.get(`${BACKEND_URL}${path}`)).status(), `${path} must not exist`).toBe(404);
    }
  });

  test("ADM-S4: The platform console offers each surface to the platform role that owns it", async ({ page }, testInfo) => {
    // The library editor, the platform administrator and an administrator of the
    // organisation, each walking the whole console. No destination is named in the walk:
    // the registry is the list, and the closing assertion is that it divides cleanly
    // between the three with nothing left over.
    test.slow();
    const editor = await consoleDestinationsOf(page, LOGINS.editor);
    await signOut(page);
    const platform = await consoleDestinationsOf(page, LOGINS.platform);
    await signOut(page);
    const admin = await consoleDestinationsOf(page, LOGINS.admin);

    expect(editor.filter((id) => platform.includes(id) || admin.includes(id))).toEqual([]);
    expect(platform.filter((id) => admin.includes(id))).toEqual([]);
    expect([...editor, ...platform, ...admin].sort()).toEqual(CONSOLE_DESTINATIONS.map((d) => d.id).sort());
    // The agents' definitions and the state of the background work are the platform
    // administrator's; the identities the organisation's own agents run as are its
    // administrator's.
    expect(platform.sort()).toEqual(['console-agents', 'console-system-health']);
    expect(admin).toEqual(['console-agent-identities']);

    // The evaluation set, the library editor's (SRC-05): the set filtered by language, the
    // baseline as the server holds it, and a question added and marked as not yet in the
    // release gate. The key carries the attempt, so a retry never collides; a question is
    // never deleted, only added, and the database is this run's own.
    await signOut(page);
    await signInAs(page, LOGINS.editor);
    const baselineAnswer = page.waitForResponse((r) => r.url().endsWith('/api/v1/eval/baseline') && r.ok());
    await page.goto('/console/evaluation');
    await expect(page.getByRole('heading', { level: 1, name: 'Evaluation' })).toBeVisible();
    // The seed holds no question: settle on the list or its empty state.
    await expect(page.locator('[data-eval-questions] [data-question-key]').or(page.getByRole('heading', { name: 'No questions yet' })).first()).toBeVisible();

    // A score nobody recorded reads Unrecorded, and a recorded one reads as its number.
    const baseline = (await (await baselineAnswer).json()) as { recallAt10: number | null; mrr: number | null };
    for (const metric of ['recallAt10', 'mrr'] as const) {
      const cell = page.locator(`[data-baseline-metric="${metric}"] [data-baseline-value]`);
      if (baseline[metric] === null) await expect(cell).toHaveText('Unrecorded');
      else await expect(cell).not.toHaveText('Unrecorded');
    }
    await expect(page.locator('[data-eval-runs] [data-run-id]').or(page.getByText('No runs recorded yet')).first()).toBeVisible();

    const key = `r-sv-e2e-${Date.now().toString(36)}-${testInfo.retry}`;
    await page.getByRole('button', { name: 'Add a question', exact: true }).click();
    const form = page.getByRole('dialog', { name: 'Add a question' });
    await expect(form.getByText(/^Not yet in the release gate\./)).toBeVisible();
    await form.getByLabel('Key', { exact: true }).fill(key);
    await form.getByLabel('Language', { exact: true }).selectOption('sv');
    await form.getByLabel('Question', { exact: true }).fill('kostnader och avgifter före tjänsten');
    await form.getByLabel('Expected records').fill('obl-costs-charges');
    const added = page.waitForResponse((r) => r.url().endsWith('/api/v1/eval/questions') && r.request().method() === 'POST' && r.ok());
    await form.getByRole('button', { name: 'Add question', exact: true }).click();
    expect(((await (await added).json()) as { inGate: boolean }).inGate).toBe(false);
    await expect(form).toBeHidden();
    await expect(page.getByText(`Added ${key}. It is not yet in the release gate.`)).toBeVisible();

    await page.getByLabel('Language', { exact: true }).selectOption('sv');
    const row = page.locator(`[data-question-key="${key}"]`);
    await expect(row).toContainText('Not yet in the release gate');
    await expect(page.locator('[data-eval-questions] [data-question-key]:not([data-lang="sv"])')).toHaveCount(0);

    // Behind the navigation, the server's own refusal: the agent definitions and the
    // system health to the library editor, a batch proposal to the platform administrator.
    // Asked with the session the page holds, outside the page, so the guard that watches
    // the page is not the one to declare them to.
    const refusal = async (path: string) => {
      const response = await page.request.get(`${BACKEND_URL}/api/v1${path}`);
      expect(response.status(), `${path} answered ${response.status()}`).toBe(403);
      return (await response.json()) as unknown;
    };
    expect(await refusal('/agent-definitions')).toMatchObject({ code: 'permission_denied', requiredPermission: 'agent_definitions.manage' });
    expect(await refusal('/console/system-health')).toMatchObject({ code: 'permission_denied', requiredPermission: 'system.health' });
    await signOut(page);
    await signInAs(page, LOGINS.platform);
    expect(await refusal(`/proposal-batches/${crypto.randomUUID()}`)).toMatchObject({ code: 'permission_denied', requiredPermission: 'proposals.review' });
    expect(await refusal('/eval/questions')).toMatchObject({ code: 'permission_denied', requiredPermission: 'eval.manage' });
  });

  // ADM-S5 as written needs the worker stopped and /health/ naming it, then source coverage
  // and recent runs on the screen. The edition's /health/ checks the database and pgvector
  // only (backend-dotnet/src/ComplianceWatch.Api/Platform/Health.cs), a journey that shares
  // its stack cannot stop the worker, and the screen that exists lists the outbox queue, the
  // scheduled jobs and the events the worker gave up. What that screen does is proved by the
  // two "system health" journeys below; the scenario needs its wording for the edition.
  test.fixme("ADM-S5: System health names what is wrong", () => {});

  test('ADM-S20 a platform administrator opens system health and reads the queue and the scheduled jobs, and nobody else gets in', async ({ page }) => {
    await signInAs(page, LOGINS.platform, '/console');
    const nav = page.getByRole('navigation', { name: 'Main' });
    await nav.getByRole('link', { name: 'System health' }).click();
    await expect(page).toHaveURL(/\/console\/system-health$/);
    await expect(page.getByRole('heading', { level: 1, name: 'System health' })).toBeVisible();

    // The queue: what waits for the worker, in words.
    const queue = page.locator('[data-queue]');
    await expect(queue.getByRole('heading', { name: 'Events waiting for the worker' })).toBeVisible();
    await expect(queue.getByText('Nothing waiting').or(queue.getByText(/^\d+ events? waiting$/)).first()).toBeVisible();

    // The scheduled jobs the worker has run since the stack started, each with its last
    // run and whether it works.
    const jobs = page.locator('[data-jobs]');
    await expect(jobs.getByRole('heading', { name: 'Scheduled jobs' })).toBeVisible();
    for (const name of ['cases.reminders', 'collab.digest', 'search.embed_backlog', 'weekly-briefing']) {
      const job = jobs.locator(`[data-job="${name}"]`);
      await expect(job).toHaveAttribute('data-failing', 'false');
      await expect(job).toContainText('Working');
      await expect(job).toContainText(/Last run /);
    }
    await expect(page.locator('[data-dead-events]').getByRole('heading', { name: 'Events the worker gave up' })).toBeVisible();
    await signOut(page);

    // A library editor does not hold system.health: no link, and the address is Restricted.
    await signInAs(page, LOGINS.editor, '/console/queue');
    await expect(page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'System health' })).toHaveCount(0);
    await page.goto('/console/system-health');
    await expect(restrictedScreen(page)).toContainText('Needs system health');
    await expect(page.locator('[data-queue], [data-jobs], [data-dead-events]')).toHaveCount(0);
    await signOut(page);

    // Nor does an administrator of the organisation.
    await signInAs(page, LOGINS.admin, '/console/agent-identities');
    await page.goto('/console/system-health');
    await expect(restrictedScreen(page)).toContainText('Needs system health');
  });

  test('ADM-S21 a platform administrator hands an event the worker gave up back to it, and the log says who did', async ({ page }) => {
    // The seed holds one event the worker gave up (Seed/E2ESeed.Admin.cs). Handing it back
    // spends it: the worker delivers it and nothing is given up any more, so a second run of
    // this journey needs a fresh stack.
    const TOPIC = 'tenant_role.seeded';
    await signInAs(page, LOGINS.platform, '/console/system-health');
    const dead = page.locator('[data-dead-events]');
    const event = dead.locator('[data-dead-event]', { hasText: TOPIC });
    await expect(event, 'the seeded given-up event is here (handing it back spends it: restart the stack)').toHaveCount(1);
    const eventId = (await event.getAttribute('data-dead-event')) ?? '';
    await expect(event).toContainText('20 failed deliveries');
    // The kind of the last error, never its message.
    await expect(event).toContainText('Last error: TimeoutException');
    await expect(page.locator('[data-queue]')).toContainText('1 given up');

    await event.getByRole('button', { name: `Hand back ${TOPIC}` }).click();
    const confirm = page.getByRole('dialog', { name: 'Hand this event back to the worker?' });
    await expect(confirm).toContainText(`The worker delivers ${TOPIC} again from the start. Do this once the cause is fixed.`);
    await confirm.getByRole('button', { name: 'Hand it back' }).click();
    await expect(page.getByText('Handed back. The worker tries it again within seconds.')).toBeVisible();
    // It is no longer given up, and the worker delivers it: nothing is left waiting.
    await expect(dead.locator(`[data-dead-event="${eventId}"]`)).toHaveCount(0);
    await expect(dead.getByRole('heading', { name: 'Nothing given up' })).toBeVisible();
    await expect(page.locator('[data-queue]')).not.toContainText('given up');
    await expect(async () => {
      await page.reload();
      await expect(page.locator('[data-queue]').getByText('Nothing waiting')).toBeVisible();
    }).toPass({ timeout: 20_000 });
    await signOut(page);

    // The hand-back is in the organisation's audit log, under the person who did it.
    await signInAs(page, LOGINS.reader);
    await openAuditLog(page);
    await page.getByLabel('Record kind').selectOption('outbox_event');
    const logged = page.locator(`[data-audit-row][data-action="outbox_event.retried"][data-subject-id="${eventId}"]`);
    await expect(logged).toContainText(TOPIC);
    await expect(logged).toContainText(`By ${LOGINS.platform.name}`);
    await expect(page.locator('[data-audit-row]:not([data-subject-type="outbox_event"])')).toHaveCount(0);
  });

  test("ACC-S11: Tenant reach needs two people, and off means off", async ({ page, browser, apiGuard }, testInfo) => {
    // ACC-08, AC-ACC2: two members holding security.manage switch reach on, one asking and
    // the other approving, each with a fresh Entra ID sign-in; either switches it off
    // alone. An entry whose own toggle is on keeps saying so whatever the organisation's
    // switch says. What the entry's own call to the register answers before and after
    // (200, then 403 tenant_reach_off) is the .NET tests' half: the stack accepts no
    // machine's token (see the note in identity.journey.spec.ts).
    test.setTimeout(180_000);
    allowAgentAccessStepUps(apiGuard);
    allowStepUp(apiGuard, /\/api\/v1\/tenant\/reach\/(requests(\/[^/]+\/(approve|reject))?|off)$/);

    // The administrator approves on this page; the one who asks works in a context of
    // their own beside it.
    await signInAs(page, LOGINS.admin);
    const asker = await browser.newContext({ baseURL: testInfo.project.use.baseURL });
    const askerPage = await asker.newPage();
    apiGuard.watch(askerPage);
    const panel = (on: Page) => on.locator('[data-tenant-reach]');
    const entryName = `ACC-S11 register reader ${Date.now()}-${testInfo.retry}`;
    let entryId: string | null = null;

    try {
      await signInAs(askerPage, LOGINS.securityAdmin, '/admin/security');
      await expect(panel(askerPage)).toHaveAttribute('data-tenant-reach', 'off');
      await askerPage.getByRole('button', { name: 'Ask to switch it on' }).click();
      await stepUpIfAsked(askerPage, LOGINS.securityAdmin, askerPage.getByText('Asked. Another member holding security manage can approve it here.'));

      // The asker is never offered the decision: the approval is someone else's.
      await expect(panel(askerPage)).toHaveAttribute('data-tenant-reach', 'pending');
      await expect(askerPage.locator('[data-reach-pending="mine"]')).toBeVisible();
      await expect(askerPage.getByRole('button', { name: 'Approve and confirm' })).toHaveCount(0);

      // The second member approves by signing in again, and reach is on.
      await page.goto('/admin/security');
      await expect(page.locator('[data-reach-pending="other"]')).toContainText(`${LOGINS.securityAdmin.name} asked to switch this on`);
      await page.getByRole('button', { name: 'Approve and confirm' }).click();
      await stepUpIfAsked(page, LOGINS.admin, page.getByText('Approved. Entries whose own reach is on read our register decisions from their next call.'));
      await expect(panel(page)).toHaveAttribute('data-tenant-reach', 'on');
      await expect(panel(page)).toContainText(`switched on by ${LOGINS.admin.name}`);

      // An entry whose own toggle is on, with an identity that may read the register.
      entryId = await registerEntry(page, LOGINS.admin, entryName);
      await allowEntryReach(page, LOGINS.admin, entryId);
      await registerEntryIdentity(page, LOGINS.admin, entryId, {
        name: `${entryName} runner`,
        issuer: 'google',
        subject: `register-reader-${Date.now()}-${testInfo.retry}@seb-agents.iam.gserviceaccount.com`,
        scopes: ['library:read', 'tenant:read'],
      });

      // Either of them switches it off, alone, by signing in again.
      await askerPage.reload();
      await expect(panel(askerPage)).toHaveAttribute('data-tenant-reach', 'on');
      await askerPage.getByRole('button', { name: 'Switch off' }).click();
      await askerPage.getByRole('dialog', { name: 'Switch off reading our register?' }).getByRole('button', { name: 'Switch off' }).click();
      await stepUpIfAsked(askerPage, LOGINS.securityAdmin, askerPage.getByText('Switched off. Every entry now reads the shared library only.'));
      await expect(panel(askerPage)).toHaveAttribute('data-tenant-reach', 'off');

      // Off means off: the entry's own toggle still says on, under the organisation's switch.
      await openEntry(page, entryId);
      await expect(page.locator('[data-entry-reach]').getByLabel('Reads our register decisions')).toBeChecked();

      // One audit row names each of them, each confirmed by signing in again.
      await page.goto('/admin/audit-log');
      await page.getByLabel('Record kind').selectOption('tenant_reach_request');
      const asked = page.locator('[data-audit-row][data-action="tenant_reach.requested"]').first();
      await expect(asked).toContainText(`By ${LOGINS.securityAdmin.name}`);
      await expect(asked.getByText('Confirmed by signing in again')).toBeVisible();
      const approved = page.locator('[data-audit-row][data-action="tenant_reach.approved"]').first();
      await expect(approved).toContainText(`By ${LOGINS.admin.name}`);
      await expect(approved.getByText('Confirmed by signing in again')).toBeVisible();
    } finally {
      // Teardown that runs on failure too: the organisation's reach ends off and the entry revoked.
      await page.goto('/admin/security');
      const state = page.locator('[data-tenant-reach]');
      await expect(state).toHaveAttribute('data-tenant-reach', /^(on|off|pending)$/);
      if ((await state.getAttribute('data-tenant-reach')) === 'on') {
        await page.getByRole('button', { name: 'Switch off' }).click();
        await page.getByRole('dialog', { name: 'Switch off reading our register?' }).getByRole('button', { name: 'Switch off' }).click();
        await stepUpIfAsked(page, LOGINS.admin, page.getByText('Switched off. Every entry now reads the shared library only.'));
      } else if ((await state.getAttribute('data-tenant-reach')) === 'pending') {
        await page.getByRole('button', { name: 'Reject' }).click();
        await stepUpIfAsked(page, LOGINS.admin, page.getByText('Rejected. It stays off, and it can be asked for again.'));
      }
      if (entryId !== null) await revokeEntry(page, LOGINS.admin, entryId);
      await asker.close();
    }
  });

  test("ADM-S18: A jurisdiction is relabelled, retired and restored by proposal, and the market that mirrors it follows", async ({ page, browser, apiGuard }, testInfo) => {
    // ADM-S18 (ADM-02, VOC-07, FP-04, I18N-01), the console half: a library editor
    // proposes new labels for a market, a second editor approves by signing in again, and
    // the organisation's regulatory scope reads the new label, because the approval moves
    // the scope term that mirrors the market in the same transaction. The retirement, the
    // agent pair and the refusals are the .NET tests' half. Finland, not Denmark: Denmark's
    // English label is read by exact text in journeys that run beside this one (FP-S8,
    // FP-S10, FP-S13), and no journey reads Finland's. Its Danish label changes with the
    // English one, and both are put back afterwards, on failure too.
    test.slow();
    allowStepUp(apiGuard, /\/proposals\/.+\/approve$/);
    const signedIn = async (login: Person, path: string): Promise<Page> => {
      const context = await browser.newContext({ baseURL: testInfo.project.use.baseURL });
      const other = await context.newPage();
      apiGuard.watch(other);
      await signInAs(other, login, path);
      return other;
    };
    const FINLAND = 'fi';
    const RENAMED = 'Republic of Finland';
    const SEEDED = 'Finland';

    await signInAs(page, LOGINS.editor, '/console/vocabularies');
    const approver = await signedIn(LOGINS.editor2, '/console/queue');
    const officer = await signedIn(LOGINS.complianceOfficer, '/admin/footprint');
    const scopeTerm = officer.locator(`[data-dimension="jurisdiction"] [data-term="${FINLAND}"]`);

    /** The editor proposes Finland's English and Danish labels; the second editor approves them. */
    async function relabel(english: string, danish: string, beforeApproval?: () => Promise<void>): Promise<void> {
      await page.goto('/console/vocabularies');
      await page.locator('[data-vocabulary-list="jurisdiction"]').click();
      await expect(page.getByRole('heading', { level: 1, name: 'Jurisdictions' })).toBeVisible();
      await page.locator(`[data-value-key="${FINLAND}"]`).getByRole('button', { name: 'Edit labels' }).click();
      const form = page.locator(`[data-labels-form="${FINLAND}"]`);
      await form.getByLabel('English', { exact: true }).fill(english);
      await form.getByLabel('Dansk', { exact: true }).fill(danish);
      await form.getByRole('button', { name: 'Send for review' }).click();
      await expect(page.locator('[data-rename-proposed]').getByText('Change fi on jurisdiction is waiting for review.')).toBeVisible();
      await beforeApproval?.();
      await approveQueueProposal(approver, LOGINS.editor2, /Change fi on jurisdiction/);
    }

    try {
      // A market's key never changes: the seed alone files one, so nothing is added here.
      await page.locator('[data-vocabulary-list="jurisdiction"]').click();
      await expect(page.locator(`[data-value-key="${FINLAND}"]`)).toBeVisible();
      await expect(page.getByRole('button', { name: 'Suggest a change' })).toHaveCount(0);
      await expect(page.locator(`[data-value-key="${FINLAND}"]`).getByRole('button', { name: /^Merge into/ })).toHaveCount(0);

      await expect(scopeTerm).toHaveText(/^Finland (In|Not in) our scope$/);

      await relabel(RENAMED, 'Republikken Finland', async () => {
        // Nothing changes until a second editor approves it.
        await officer.reload();
        await expect(scopeTerm).toHaveText(/^Finland (In|Not in) our scope$/);
      });
      await officer.reload();
      await expect(scopeTerm).toHaveText(/^Republic of Finland (In|Not in) our scope$/);
    } finally {
      await officer.goto('/admin/footprint');
      await expect(scopeTerm).toBeVisible();
      if (((await scopeTerm.textContent()) ?? '').startsWith(RENAMED)) {
        await relabel(SEEDED, SEEDED);
        await officer.reload();
      }
      await expect(scopeTerm).toHaveText(/^Finland (In|Not in) our scope$/);
    }
  });
});

// Scenarios the SEB edition does not have (the line under each heading in
// backend/apps/governance/app.md says so): other banks created and invited from the console,
// and the first deploy of the other stack (ADM-S8, whose journey was the cold start). Their
// journeys are deleted. The other edition's coverage gate
// (backend/scripts/requirements_coverage.py) looks for each scenario's ID in a title here, so
// the titles stay as stubs, outside @seb, until that gate reads the edition mark.
test.describe('governance: not in the SEB edition', () => {
  test.fixme('ADM-S6: A tenant is created from the console with its first administrator invited', () => {});
  test.fixme("ADM-S8: A deploy's own seeds carry an empty database to a working bank", () => {});
  test.fixme("ADM-S19: The console shows whether a bank's first administrator has joined, and sends the invitation again", () => {});
});
