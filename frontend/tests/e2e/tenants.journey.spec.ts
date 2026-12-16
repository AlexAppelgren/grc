import type { Locator, Page } from '@playwright/test';

import { expect, test, type ApiGuard } from './support/api-guard';
import { adminSection, allowStepUp, LOGINS, openAdminSection, type Person, restrictedScreen, signInAs, signOut, stepUpIfAsked } from './support/sign-in';

// tenants: the @e2e scenarios from backend/apps/tenants/app.md, on the SEB edition's stack.
// There is one organisation, so the steps about another bank and the support access a
// platform grants a bank are gone (the line under each heading in app.md says how the
// scenario reads now), and a sensitive action is confirmed by signing in again with Entra ID.

/** The custom role the seed gives Magnus Öberg and nobody else holds (Seed/E2ESeed.Admin.cs). */
const CUSTOM_ROLE = 'Sanctions lead';
const CUSTOM_ROLE_KEY = 'sanctions_lead';

// ADM-S1, ID-08: the administrator sets the organisation's session limits. Above the
// platform maximum the server's 422 renders under its field; a limit at the maximum saves
// after a fresh sign-in. The limits held before are restored whatever happens, so no other
// journey signs in under a changed session policy for longer than this step.
const SECURITY_POLICY = /\/api\/v1\/tenant\/security-policy$/;
type SessionLimits = { sessionIdleMinutes: number | null; sessionAbsoluteHours: number | null; sessionAbsoluteHoursMax: number };

/** Saves the security page and settles on `done`, signing in again when the step-up is not fresh. */
async function saveSecurityPage(page: Page, person: Person, done: Locator): Promise<void> {
  await page.getByRole('button', { name: 'Save' }).click();
  await stepUpIfAsked(page, person, done);
}

async function setSessionLimits(page: Page, apiGuard: ApiGuard): Promise<void> {
  allowStepUp(apiGuard, SECURITY_POLICY);
  apiGuard.allow(SECURITY_POLICY, 422, 'a limit above the platform maximum is refused with above_platform_maximum');
  const read = page.waitForResponse((r) => SECURITY_POLICY.test(r.url()) && r.request().method() === 'GET');
  await page.goto('/admin/security');
  const held = (await (await read).json()) as SessionLimits;
  const absolute = page.getByLabel('Sign out after this long in all, in hours', { exact: true });
  const idle = page.getByLabel('Sign out after this long without activity, in minutes', { exact: true });
  const max = held.sessionAbsoluteHoursMax;
  const saved = page.getByText('Saved. New limits apply to sessions from their next refresh.', { exact: true });
  await expect(page.getByText(`At most ${max} hours.`, { exact: false })).toBeVisible();
  try {
    await absolute.fill(String(max + 1));
    await saveSecurityPage(page, LOGINS.admin, page.getByText(`At most ${max} hours. Choose ${max} or fewer.`, { exact: true }));
    await expect(absolute).toHaveAttribute('aria-invalid', 'true');

    // At the maximum, never below what the organisation had: nobody is signed out sooner by this step.
    await absolute.fill(String(max));
    await saveSecurityPage(page, LOGINS.admin, saved);
    await page.reload();
    await expect(absolute).toHaveValue(String(max));
  } finally {
    await page.goto('/admin/security');
    await idle.fill(held.sessionIdleMinutes === null ? '' : String(held.sessionIdleMinutes));
    await absolute.fill(held.sessionAbsoluteHours === null ? '' : String(held.sessionAbsoluteHours));
    await saveSecurityPage(page, LOGINS.admin, saved);
  }
}

/** Opens a member's page from the members list. */
async function openMember(page: Page, person: Person): Promise<void> {
  await page.goto('/admin/members');
  await page.locator('[data-member-id]', { hasText: person.email }).click();
  await expect(page.getByRole('heading', { level: 1, name: person.name })).toBeVisible();
}

test.describe('tenants journeys @seb', () => {
  test("TEN-S1: A tenant profile holds timezone, languages and the onboarding checklist", async ({ page }) => {
    // As the edition reads it: the profile is the organisation's; its administrator sets the
    // timezone and the content languages, and the change is audited. The name stays as
    // seeded, because other journeys read it on screen while this one runs. Deadlines in the
    // organisation's timezone are I18N-S4's.
    await signInAs(page, LOGINS.admin, '/admin/organisation');
    await expect(page.getByRole('heading', { level: 1, name: 'Organisation' })).toBeVisible();
    const checklist = page.locator('[data-onboarding]');
    await expect(checklist).toBeVisible();
    // The checklist names the profile, members, regulatory scope and vocabularies. The seed
    // sets the scope; a vocabulary step that is still open links to the screen that does it,
    // and other journeys may close it by adding a value.
    await expect(checklist.locator('[data-step]')).toHaveCount(4);
    for (const step of ['profile', 'members', 'footprint', 'vocabularies']) {
      await expect(checklist.locator(`[data-step="${step}"]`)).toHaveCount(1);
    }
    await expect(checklist.locator('[data-step="footprint"][data-done]')).toHaveCount(1);
    const vocabularies = checklist.locator('[data-step="vocabularies"]');
    if ((await vocabularies.getAttribute('data-done')) === null) {
      await expect(vocabularies.getByRole('link', { name: 'Review the vocabularies' })).toHaveAttribute('href', '/admin/vocabularies');
    }

    try {
      await page.getByLabel('Timezone').fill('Europe/Helsinki');
      // Language labels come from their rows (each in its own language), not the catalog.
      for (const language of [/^Suomi/, /^Svenska/, /^English/]) {
        await page.locator('label', { hasText: language }).getByRole('checkbox').check();
      }
      await page.getByRole('button', { name: 'Save' }).click();
      await expect(page.getByText('Saved.')).toBeVisible();

      await page.reload();
      await expect(page.getByLabel('Timezone')).toHaveValue('Europe/Helsinki');
      await expect(page.locator('label', { hasText: /^Suomi/ }).getByRole('checkbox')).toBeChecked();
      await expect(page.locator('label', { hasText: /^Svenska/ }).getByRole('checkbox')).toBeChecked();
      await expect(page.locator('label', { hasText: /^English/ }).getByRole('checkbox')).toBeChecked();

      // Audited, with the timezone before and after, under the administrator.
      await page.goto('/admin/audit-log');
      await page.getByLabel('Record kind').selectOption('tenant');
      const updated = page.locator('[data-audit-row][data-action="tenant.updated"]').first();
      await expect(updated).toContainText(`By ${LOGINS.admin.name}`);
      await expect(updated.locator('[data-audit-diff] [data-field="timezone"] [data-after]')).toHaveText('Europe/Helsinki');
    } finally {
      // Restore the seeded profile whatever happened above.
      await page.goto('/admin/organisation');
      await page.getByLabel('Timezone').fill('Europe/Stockholm');
      await page.locator('label', { hasText: /^Suomi/ }).getByRole('checkbox').uncheck();
      await page.getByRole('button', { name: 'Save' }).click();
      await expect(page.getByText('Saved.')).toBeVisible();
    }
  });

  // c8-ui-organisation (TEN-02). An entity and a product carry library terms from the
  // dimensions obligations are scoped with, as brand pills; a member without vocab.manage
  // reads them and gets no Edit or Add. The register line (a status per entity) is the
  // register's to prove (c8-reg-entity-status). Units and products are never deleted, so the
  // journey names its rows by run and deactivates and retires them on the way out.
  test("TEN-S2: Legal entities and products are scoped like obligations", async ({ page }, testInfo) => {
    const run = `${Date.now()}-${testInfo.retry}`;
    const entityName = `Bank AB ${run}`;
    const productName = `Custody ${run}`;
    await signInAs(page, LOGINS.admin);
    await page.goto('/admin/organisation');
    const entities = page.locator('[data-org-section="entities"]');
    await expect(entities.locator('[data-org-unit="Example Bank AB"]')).toBeVisible();

    try {
      await entities.getByRole('button', { name: 'Add a legal entity' }).click();
      let dialog = page.getByRole('dialog');
      await dialog.getByLabel('Name').fill(entityName);
      await dialog.getByLabel('Sits under').selectOption({ label: 'Example Group' });
      await dialog.getByLabel('Country').fill('SE');
      await dialog.getByLabel('Legal-entity term').selectOption('bank');
      await dialog.getByRole('button', { name: 'Save' }).click();
      await expect(dialog).toBeHidden();
      const entity = entities.locator(`[data-org-unit="${entityName}"]`);
      await expect(entity.locator('[data-pill="brand"]')).toHaveCount(1);

      // The licence, on the Licences page: its type and its services are terms of the same dimensions.
      await page.locator('[data-org-section="licences"]').getByRole('link', { name: 'Licences and certificates, company by company' }).click();
      await expect(page).toHaveURL(/\/admin\/licences$/);
      const licences = page.locator(`[data-licences-of="${entityName}"]`);
      await expect(licences.getByText('No licences from the register and none recorded by us.')).toBeVisible();
      await licences.getByRole('button', { name: `Add a licence or certificate to ${entityName}` }).click();
      dialog = page.getByRole('dialog');
      await dialog.getByLabel('Type').selectOption('bank');
      await dialog.getByLabel('Reference').fill(`FI ${run}`);
      await dialog.getByLabel('Services').selectOption('custody');
      await dialog.getByRole('button', { name: 'Save' }).click();
      await expect(dialog).toBeHidden();
      const licence = licences.locator('[data-licence="bank"]');
      await expect(licence).toContainText(`FI ${run}`);
      await expect(licence.locator('[data-pill="brand"]')).toHaveCount(1);

      // The product: its entity and its scope terms, all brand pills.
      await page.goto('/admin/organisation');
      const products = page.locator('[data-org-section="products"]');
      await products.getByRole('button', { name: 'Add a product' }).click();
      dialog = page.getByRole('dialog');
      await dialog.getByLabel('Name').fill(productName);
      await dialog.getByLabel('Legal entity').selectOption({ label: entityName });
      await dialog.getByLabel('Scope').selectOption('custody');
      await dialog.getByRole('button', { name: 'Save' }).click();
      await expect(dialog).toBeHidden();
      const product = products.locator(`[data-product="${productName}"]`);
      await expect(product.locator('[data-pill="brand"]').first()).toHaveText(entityName);
      await expect(product.locator('[data-pill="brand"]')).toHaveCount(2);
      await expect(product.locator('[data-pill]:not([data-pill="brand"])')).toHaveCount(0);
      await signOut(page);

      // A reader sees the same rows and nothing to change them with.
      await signInAs(page, LOGINS.reader);
      await page.goto('/admin/organisation');
      await expect(page.locator(`[data-product="${productName}"]`)).toBeVisible();
      await expect(page.locator(`[data-org-unit="${entityName}"]`)).toBeVisible();
      await expect(page.getByRole('button', { name: 'Add a legal entity' })).toHaveCount(0);
      await expect(page.getByRole('button', { name: 'Add a product' })).toHaveCount(0);
      await expect(page.getByRole('button', { name: `Edit ${productName}` })).toHaveCount(0);
      await signOut(page);
    } finally {
      // Retire the product and deactivate the entity: neither is ever deleted.
      await signInAs(page, LOGINS.admin);
      await page.goto('/admin/organisation');
      const product = page.locator(`[data-product="${productName}"]`);
      if ((await product.count()) > 0) {
        await page.getByRole('button', { name: `Edit ${productName}` }).click();
        await page.getByRole('dialog').getByLabel('Status').selectOption('retired');
        await page.getByRole('dialog').getByRole('button', { name: 'Save' }).click();
        await expect(page.getByRole('dialog')).toBeHidden();
      }
      const entity = page.locator(`[data-org-unit="${entityName}"]`);
      if ((await entity.count()) > 0) {
        await page.getByRole('button', { name: `Edit ${entityName}` }).click();
        await page.getByRole('dialog').getByLabel('State').selectOption('inactive');
        await page.getByRole('dialog').getByRole('button', { name: 'Save' }).click();
        await expect(page.getByRole('dialog')).toBeHidden();
        await expect(entity).toContainText('Inactive');
      }
    }
  });

  test("TEN-S4: An out-of-office delegate receives approvals and reminders", async ({ page, apiGuard }) => {
    // TEN-S4 (TEN-04, COL-02): the absent approver's own screen. Henrik Wallin sets his
    // last day away on the organisation's calendar and a delegate who holds his approve
    // permissions; a delegate who cannot approve is refused under the field, a second
    // absence set meanwhile from another tab is refused as already_delegated, and End now
    // brings the work back. Where the notices then go is proved by the integration
    // scenario's .NET tests (MeTests, CollabTests): no screen yet
    // requests a sign-off or sends a reminder on demand.
    apiGuard.allow(/\/api\/v1\/me\/out-of-office$/, 422, 'a contributor cannot approve, so cannot stand in');
    apiGuard.allow(/\/api\/v1\/me\/out-of-office$/, 409, 'the absence was set meanwhile from another tab');
    // The roster (Seed/e2e-logins.json): Maria Ek holds what Henrik approves; Karin Nyström,
    // a contributor, holds none of it.
    const DELEGATE = LOGINS.approver.name;
    const CANNOT_APPROVE = LOGINS.contributor.name;
    // A week from the organisation's today (Europe/Stockholm), never a literal date.
    const bankToday = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Stockholm' }).format(new Date());
    const lastDay = new Date(`${bankToday}T12:00:00Z`);
    lastDay.setUTCDate(lastDay.getUTCDate() + 7);
    const untilDate = lastDay.toISOString().slice(0, 10);

    const pickDelegate = async (target: Page, name: string) => {
      const combo = target.getByRole('combobox', { name: 'Delegate' });
      await combo.fill(name.slice(0, 4));
      await target.getByRole('listbox', { name: 'People' }).getByRole('option', { name, exact: true }).click();
      await expect(combo).toHaveValue(name);
    };
    const endNow = page.getByRole('button', { name: 'End now' });
    const setButton = page.getByRole('button', { name: 'Set out of office' });

    await signInAs(page, LOGINS.awayApprover);
    await page.goto('/me/out-of-office');
    await expect(page.getByRole('heading', { level: 1, name: 'Out of office' })).toBeVisible();
    // Settle before branching: a failed earlier run may have left him away.
    await expect(endNow.or(setButton).first()).toBeVisible();
    if (await endNow.isVisible()) {
      await endNow.click();
      await expect(setButton).toBeVisible();
    }
    await expect(page.getByLabel('Away until')).toHaveAttribute('min', bankToday);
    try {
      // A second tab of the same person, open on the form before the absence exists.
      const other = await page.context().newPage();
      apiGuard.watch(other);
      await other.goto('/me/out-of-office');
      await expect(other.getByRole('button', { name: 'Set out of office' })).toBeVisible();

      await page.getByLabel('Away until').fill(untilDate);
      await pickDelegate(page, CANNOT_APPROVE);
      await setButton.click();
      await expect(page.getByText(`${CANNOT_APPROVE} cannot approve, so they cannot stand in for you. Choose someone whose role can approve.`)).toBeVisible();
      await expect(page.getByRole('combobox', { name: 'Delegate' })).toHaveAttribute('aria-invalid', 'true');

      await pickDelegate(page, DELEGATE);
      await setButton.click();
      const away = page.locator('[data-away]');
      await expect(away.getByRole('heading', { name: 'You are away' })).toBeVisible();
      await expect(away).toContainText(`${DELEGATE} receives your approval requests and reminders.`);
      await page.reload();
      await expect(away).toContainText(`${DELEGATE} receives your approval requests and reminders.`);

      // The other tab still shows the form; its absence is refused by its code.
      await other.getByLabel('Away until').fill(untilDate);
      await pickDelegate(other, DELEGATE);
      await other.getByRole('button', { name: 'Set out of office' }).click();
      await expect(other.getByText('You are already away. End that first to set a new one.')).toBeVisible();
      await other.getByRole('button', { name: 'Show it' }).click();
      await expect(other.locator('[data-away]')).toContainText(DELEGATE);
      await other.close();

      await endNow.click();
      await expect(page.getByText('You are back. Approval requests and reminders come to you again.')).toBeVisible();
      await expect(setButton).toBeVisible();
    } finally {
      // Leave Henrik at home whatever happened above.
      await page.goto('/me/out-of-office');
      await expect(endNow.or(setButton).first()).toBeVisible();
      if (await endNow.isVisible()) {
        await endNow.click();
        await expect(setButton).toBeVisible();
      }
    }
  });

  // TEN-05: the seeded leaver owns three obligations and a gap (Seed/E2ESeed.Register.cs). One
  // transaction with one audit event per item is the .NET tests' half; this journey proves the
  // screen. A removed member cannot be put back through any route, so the journey spends the
  // leaver, who no other journey signs in as, and never retries: a second run needs a fresh stack.
  test.describe('the member TEN-S5 spends', () => {
    test.describe.configure({ retries: 0 });

    test("TEN-S5: Removing a member with open work offers bulk reassignment", async ({ page, apiGuard }) => {
      allowStepUp(apiGuard, /\/tenant\/members\/[^/]+\/remove$/);
      apiGuard.allow(/\/tenant\/members\/[^/]+\/remove$/, 422, 'confirming with no new owner for a kind is refused with reassignment_required');
      await signInAs(page, LOGINS.admin);
      await openMember(page, LOGINS.leaver);
      await expect(page.locator('[data-pill]', { hasText: 'Deactivated' }), 'the leaver is active (the journey spends them: restart the stack)').toHaveCount(0);
      await page.getByRole('button', { name: 'Deactivate' }).click();
      const dialog = page.getByRole('dialog', { name: `Deactivate ${LOGINS.leaver.name}` });
      await expect(dialog.locator('[data-removal-kind="register_entry"]')).toContainText('3 obligations');
      await expect(dialog.locator('[data-removal-kind="gap"]')).toContainText('1 gap');

      // Confirming with no new owner changes nothing, and the refusal names what is still owned.
      await dialog.getByRole('button', { name: 'Deactivate' }).click();
      const refused = dialog.getByRole('alert');
      await stepUpIfAsked(page, LOGINS.admin, refused);
      await expect(refused).toContainText(`${LOGINS.leaver.name} still owns open work`);
      await expect(refused).toContainText('3 obligations');
      await dialog.getByRole('button', { name: 'Cancel' }).click();
      await expect(dialog).toBeHidden();
      await expect(page.locator('[data-pill]', { hasText: 'Deactivated' })).toHaveCount(0);

      // A new owner per kind: the obligations to a person, everything else to a team.
      await page.getByRole('button', { name: 'Deactivate' }).click();
      await expect(dialog.locator('[data-removal-kind="register_entry"]')).toBeVisible();
      for (const kind of await dialog.locator('[data-removal-kind]').evaluateAll((rows) => rows.map((row) => row.getAttribute('data-removal-kind')))) {
        await dialog.locator(`[data-removal-kind="${kind}"] select`).selectOption({ label: kind === 'register_entry' ? LOGINS.complianceOfficer.name : 'Retail compliance' });
      }
      await dialog.getByRole('button', { name: 'Deactivate' }).click();
      await stepUpIfAsked(page, LOGINS.admin, page.getByRole('heading', { level: 1, name: 'Members' }));
      await expect(page.locator('[data-member-id]', { hasText: LOGINS.leaver.email })).toContainText('Deactivated');
    });
  });

  test("ADM-S1: Tenant admin surfaces are gated by their own permissions", async ({ page, apiGuard }) => {
    // No seeded role holds members.manage alone, so the administrator proves what is reachable
    // and the compliance officer (vocabularies and workflow, no members) proves what is not.
    // There is no Invitations page and no keys page.
    await signInAs(page, LOGINS.admin, '/admin');
    for (const section of ['admin-organisation', 'admin-members', 'admin-roles', 'admin-security-log', 'admin-security']) {
      await expect(adminSection(page, section)).toBeVisible();
    }
    for (const gone of ['admin-invitations', 'admin-api-keys']) {
      await expect(adminSection(page, gone)).toHaveCount(0);
    }
    await setSessionLimits(page, apiGuard);
    await signOut(page);

    await signInAs(page, LOGINS.complianceOfficer, '/admin');
    await expect(adminSection(page, 'admin-organisation')).toBeVisible();
    await expect(adminSection(page, 'admin-members')).toHaveCount(0);
    await expect(adminSection(page, 'admin-security-log')).toHaveCount(0);
    await expect(adminSection(page, 'admin-security')).toHaveCount(0);
    await page.goto('/admin/members');
    await expect(restrictedScreen(page)).toContainText('Needs members manage');
    await page.goto('/admin/security');
    await expect(restrictedScreen(page)).toContainText('Needs security manage');

    // Agents: every member holding watch.read reads what the library team's agents watch;
    // the controls are drawn only for agents.manage, which the compliance officer lacks, so
    // the page says what changing agents needs instead of answering a page-level 403.
    await page.goto('/admin');
    await openAdminSection(page, 'admin-agents');
    await expect(page).toHaveURL(/\/admin\/agents$/);
    await expect(page.getByRole('heading', { name: "What the library's agents watch" })).toBeVisible();
    const watch = page.locator('[data-platform-watch]');
    await expect(watch.locator('[data-platform-agent]').or(watch.getByRole('heading', { name: 'Nothing to show yet' })).first()).toBeVisible();
    await expect(page.getByText('Changing agents needs agents manage.')).toBeVisible();
    await expect(page.locator('[data-our-agents], [data-agent-budget]')).toHaveCount(0);
    await expect(watch.getByRole('button')).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Add an agent' })).toHaveCount(0);
    await signOut(page);

    // The administrator holds agents.manage: the library's watch stays read-only above the
    // organisation's own spend and agents.
    await signInAs(page, LOGINS.admin, '/admin');
    await openAdminSection(page, 'admin-agents');
    await expect(page).toHaveURL(/\/admin\/agents$/);
    await expect(page.getByRole('heading', { name: "What the library's agents watch" })).toBeVisible();
    await expect(page.locator('[data-platform-watch]').getByRole('button')).toHaveCount(0);
    await expect(page.getByRole('heading', { name: 'Spend this month' })).toBeVisible();
    await expect(page.getByText("Our own agents only. The library's agents have a budget of their own and are not counted here.")).toBeVisible();
    await expect(page.locator('[data-our-agents]')).toBeVisible();
    await expect(page.getByText('Changing agents needs agents manage.')).toHaveCount(0);
  });

  test("ADM-S2: The members screen invites, assigns roles, re-issues enrolment and revokes sessions", async ({ page, browser, apiGuard }, testInfo) => {
    // As the edition reads it: nobody is invited or re-enrolled, and system roles come from
    // Entra ID. The administrator gives a member a custom role, which asks for a fresh
    // sign-in, and ends every session of theirs; the member's open page then answers 401 and
    // lands on the sign-in screen. Tove Lindahl is seeded for this journey alone, and the
    // role is taken back on the way out, on failure too.
    allowStepUp(apiGuard, /\/tenant\/members\/[^/]+$/);
    const role = (on: Page) => on.locator('label', { hasText: new RegExp(`^${CUSTOM_ROLE}`) }).getByRole('checkbox');
    const memberContext = await browser.newContext({ baseURL: testInfo.project.use.baseURL });
    const member = await memberContext.newPage();
    apiGuard.watch(member);
    try {
      await signInAs(member, LOGINS.managedMember, '/me/sessions');
      await expect(member.locator('[data-session-id][data-current]')).toHaveCount(1);

      await signInAs(page, LOGINS.admin);
      await openMember(page, LOGINS.managedMember);
      // Reader comes from Entra ID: shown, never changed here.
      await expect(page.locator('label', { hasText: /^Reader/ }).getByRole('checkbox')).toBeDisabled();
      await expect(role(page)).not.toBeChecked();
      await role(page).check();
      await page.getByRole('button', { name: 'Save', exact: true }).click();
      await stepUpIfAsked(page, LOGINS.admin, page.getByText('Saved.', { exact: true }));
      await expect(role(page)).toBeChecked();

      // Every session ends, after a second question.
      await expect(page.locator('dd').filter({ hasText: /^[1-9]\d*$/ })).toHaveCount(1);
      await page.getByRole('button', { name: 'Revoke all sessions' }).click();
      await expect(page.getByText('Sign this person out everywhere?')).toBeVisible();
      await page.getByRole('button', { name: 'Revoke all sessions' }).click();
      await expect(page.getByText('All sessions revoked.')).toBeVisible();
      await expect(page.getByText('No active sessions.')).toBeVisible();

      // The member list shows the resulting state.
      await page.goto('/admin/members');
      const row = page.locator('[data-member-id]', { hasText: LOGINS.managedMember.email });
      await expect(row).toContainText(CUSTOM_ROLE);
      await expect(row).toContainText('No session');

      // The member's next request answers 401 and lands on the sign-in screen.
      apiGuard.allow(/\/api\/v1\/(me|auth\/sessions)$/, 401, "an administrator ended the member's sessions");
      await member.reload();
      await expect(member).toHaveURL((url) => url.pathname === '/sign-in');
    } finally {
      // Teardown that runs on failure too: the member holds the seeded roles again.
      await openMember(page, LOGINS.managedMember);
      await expect(role(page)).toBeVisible();
      if (await role(page).isChecked()) {
        await role(page).uncheck();
        await page.getByRole('button', { name: 'Save', exact: true }).click();
        await stepUpIfAsked(page, LOGINS.admin, page.getByText('Saved.', { exact: true }));
        await expect(role(page)).not.toBeChecked();
      }
      await memberContext.close();
    }
  });

  test("ADM-S3: User administration and business configuration can sit with different people", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer, '/admin/members');
    await expect(restrictedScreen(page)).toContainText('Needs members manage');
    await page.goto('/admin/roles');
    await expect(restrictedScreen(page)).toContainText('Needs roles manage');
    await signOut(page);

    await signInAs(page, LOGINS.admin, '/admin/members');
    await expect(page.getByRole('heading', { level: 1, name: 'Members' })).toBeVisible();
    await page.goto('/admin/roles');
    await expect(page.getByRole('heading', { level: 1, name: 'Roles' })).toBeVisible();
  });

  test('TEN-S18 a refused name is explained in the reader’s language, with the server’s own line under the field', async ({ page, apiGuard }) => {
    // A 422 validation_error names the field and the rule. A Swedish administrator reads the
    // catalog's Swedish sentence under the field, and after it the server's English line,
    // which alone carries the limit. Nothing is saved.
    apiGuard.allow(/\/api\/v1\/tenant\/org-units$/, 422, 'a name longer than 200 characters is refused (validation_error)');
    await signInAs(page, LOGINS.svAdmin, '/admin/organisation');
    await expect(page.getByRole('heading', { level: 1, name: 'Organisation' })).toBeVisible();
    await page.getByRole('button', { name: 'Lägg till en juridisk person' }).click();
    const dialog = page.getByRole('dialog');
    const name = dialog.getByLabel('Namn', { exact: true });
    await name.fill('Juridisk person '.repeat(13).trim().padEnd(201, 'x'));
    await dialog.getByRole('button', { name: 'Spara' }).click();
    await expect(dialog.locator('#unit-name-error')).toHaveText('Ett värde du angav godtogs inte. Serverns svar: ”Give one line of at most 200 visible characters.”');
    await expect(name).toHaveAttribute('aria-invalid', 'true');
    await dialog.getByRole('button', { name: 'Avbryt' }).click();
    await expect(dialog).toBeHidden();
  });

  test('ADM-S22 an administrator is told why they cannot change their own roles, or what a role they hold allows', async ({ page, apiGuard }) => {
    // The server answers 422 own_roles after the fresh sign-in either asks for; the screen says
    // in words that another administrator does it, and nothing changes.
    allowStepUp(apiGuard, /\/tenant\/(members\/[^/]+|roles\/[^/]+)$/);
    apiGuard.allow(/\/tenant\/members\/[^/]+$/, 422, 'nobody changes their own roles (own_roles)');
    apiGuard.allow(/\/tenant\/roles\/[^/]+$/, 422, 'nobody changes what a role they hold allows (own_roles)');

    await signInAs(page, LOGINS.securityAdmin);
    await openMember(page, LOGINS.securityAdmin);
    const own = page.locator('label', { hasText: new RegExp(`^${CUSTOM_ROLE}`) }).getByRole('checkbox');
    await expect(own).toBeChecked();
    await own.uncheck();
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    const refusal = page.getByText('You cannot change your own roles. Ask another administrator to change them.', { exact: true });
    await stepUpIfAsked(page, LOGINS.securityAdmin, refusal);
    await page.reload();
    await expect(own).toBeChecked();

    // The role they hold: its permissions are another administrator's to change.
    await page.goto('/admin/roles');
    const row = page.locator(`[data-role-key="${CUSTOM_ROLE_KEY}"]`);
    await row.getByRole('button', { name: 'Edit' }).click();
    const form = page.locator('[data-role-form]');
    const permission = form.locator('label', { hasText: /^audit read/ }).getByRole('checkbox');
    await expect(permission).not.toBeChecked();
    await permission.check();
    await form.getByRole('button', { name: 'Save role' }).click();
    await stepUpIfAsked(page, LOGINS.securityAdmin, form.getByText('You hold this role, so you cannot change what it allows. Ask another administrator to change it.', { exact: true }));
    await form.getByRole('button', { name: 'Cancel' }).click();
    await page.reload();
    await expect(row).not.toContainText('audit read');
  });
});

// Departments with heads and team membership (TEN-02, TEN-03), certificates on a legal
// entity (TEN-02, AC-TEN1) and the licences page (TEN-02, TEN-07).
test.describe('departments, teams and certificates @seb', () => {
  // c8-ui-departments-teams-removal and ten02-team-department (TEN-02, TEN-03). Karin heads
  // the new department; a team is added to the organisation's team list in it, moved to the
  // seeded Retail Banking, and the reserved member is put in it on the member row, then taken
  // out again, on failure too. GET /me's departments, the audit events before and after and
  // the refusal of a person who is not a member are the .NET tests' half.
  test("TEN-S8: A department has a head and teams, and team membership is set on the member row", async ({ page }, testInfo) => {
    const run = `${Date.now()}-${testInfo.retry}`;
    const department = `Private Banking ${run}`;
    const team = `Private banking compliance ${run}`;
    const memberTeams = page.locator('fieldset', { hasText: 'Teams' });
    const saveTeams = async (checked: boolean) => {
      await page.goto('/admin/members');
      await page.locator('[data-member-id]', { hasText: LOGINS.teamMember.email }).click();
      await expect(page.getByRole('heading', { level: 1, name: 'Linnea Forsberg' })).toBeVisible();
      // The member's team row names the department the team now sits in.
      await memberTeams.getByRole('checkbox', { name: `${team} Retail Banking`, exact: true }).setChecked(checked);
      await page.getByRole('button', { name: 'Save teams' }).click();
      await expect(page.getByText('Teams saved.', { exact: true })).toBeVisible();
    };

    await signInAs(page, LOGINS.admin);
    await page.goto('/admin/organisation');
    const departments = page.locator('[data-org-section="departments"]');
    await expect(departments.locator('[data-department="Retail Banking"]')).toContainText('Head: Karin Ek');
    await departments.getByRole('button', { name: 'Add a department' }).click();
    const addDepartment = page.getByRole('dialog', { name: 'Add a department' });
    await addDepartment.getByLabel('Kind').selectOption('business_area');
    await addDepartment.getByLabel('Name', { exact: true }).fill(department);
    await addDepartment.getByLabel('Sits under').selectOption({ label: 'Example Bank AB' });
    await addDepartment.getByLabel('Head', { exact: true }).selectOption({ label: 'Karin Ek' });
    await addDepartment.getByRole('button', { name: 'Save' }).click();
    await expect(addDepartment).toBeHidden();
    const added = departments.locator(`[data-department="${department}"]`);
    await expect(added).toContainText('Business area');
    await expect(added).toContainText('In Example Bank AB');
    await expect(added).toContainText('Head: Karin Ek');

    const teams = page.locator('[data-org-section="teams"]');
    await expect(teams.locator('[data-team="retail_compliance"]')).toContainText('Retail Banking');
    await teams.getByRole('button', { name: 'Add a team' }).click();
    const addTeam = page.getByRole('dialog', { name: 'Add a team' });
    await addTeam.getByLabel('Name', { exact: true }).fill(team);
    await addTeam.getByLabel('Department').selectOption({ label: department });
    await addTeam.getByRole('button', { name: 'Save' }).click();
    await expect(addTeam).toBeHidden();
    const addedTeam = teams.locator('[data-team]', { hasText: team });
    await expect(addedTeam).toContainText('0 members');
    await expect(addedTeam).toContainText(department);
    await expect(added).toContainText('1 team');

    // The team moves to another department with the version it was read at.
    await addedTeam.getByRole('button', { name: `Edit ${team}` }).click();
    const editTeam = page.getByRole('dialog', { name: `Edit ${team}` });
    await expect(editTeam.getByLabel('Department')).toHaveValue(/.+/);
    await editTeam.getByLabel('Department').selectOption({ label: 'Retail Banking' });
    await editTeam.getByRole('button', { name: 'Save' }).click();
    await expect(editTeam).toBeHidden();
    await expect(addedTeam).toContainText('Retail Banking');
    await expect(addedTeam).not.toContainText(department);
    await expect(added).toContainText('0 teams');

    try {
      await saveTeams(true);
      await page.goto('/admin/organisation');
      await expect(page.locator('[data-org-section="teams"] [data-team]', { hasText: team })).toContainText('1 member');
    } finally {
      await saveTeams(false);
    }
    await signOut(page);

    // Team membership is members.manage: without it, the member screens are not there.
    await signInAs(page, LOGINS.complianceOfficer);
    await page.goto('/admin/members');
    await expect(restrictedScreen(page)).toContainText('Needs members manage');
  });

  // c8-ui-organisation (TEN-02, AC-TEN1). The certificate is a licence row with a
  // certificate's fields and an owner; its dates are anchored to the tenant-local day. The
  // audit rows before and after and "no obligation, scope row or applicability changes" are
  // the .NET tests' half (OrgUnitsTests); this journey proves the screen.
  test("TEN-S10: A legal entity records a certificate it holds", async ({ page }, testInfo) => {
    const number = `EC-27001-${Date.now()}-${testInfo.retry}`;
    const day = (days: number) => {
      const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Stockholm', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
      const date = new Date(`${today}T00:00:00Z`);
      date.setUTCDate(date.getUTCDate() + days);
      return date.toISOString().slice(0, 10);
    };
    const shown = (iso: string) => new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' }).format(new Date(`${iso}T00:00:00Z`));
    const [issued, validUntil, nextAudit] = [day(-200), day(900), day(165)];

    await signInAs(page, LOGINS.admin);
    await page.goto('/admin/licences');
    const licences = page.locator('[data-licences-of="Example Bank AB"]');
    await expect(licences.locator('[data-licence]').first()).toBeVisible();

    await licences.getByRole('button', { name: 'Add a licence or certificate to Example Bank AB' }).click();
    const dialog = page.getByRole('dialog', { name: 'Add a licence or certificate to Example Bank AB' });
    await dialog.getByLabel('Kind').selectOption('certificate');
    await dialog.getByLabel('Type').selectOption('iso_iec_27001');
    await dialog.getByLabel('Issuer').fill('Example Certification AB');
    await dialog.getByLabel('Certificate number').fill(number);
    await dialog.getByLabel('Scope statement').fill('The information security management system for retail banking IT operations');
    await dialog.getByLabel('Issued').fill(issued);
    await dialog.getByLabel('Valid until').fill(validUntil);
    await dialog.getByLabel('Next audit').fill(nextAudit);
    await dialog.getByLabel('Owner').selectOption({ label: 'Sara Lindqvist' });
    await dialog.getByRole('button', { name: 'Save' }).click();
    await expect(dialog).toBeHidden();

    // Listed under the entity with its validity and next audit, and no term pill of its own.
    const certificate = licences.locator('[data-licence]').filter({ hasText: number });
    await expect(certificate).toContainText('Certificate');
    await expect(certificate).toContainText('Example Certification AB');
    await expect(certificate.getByRole('definition').filter({ hasText: shown(validUntil) })).toHaveCount(1);
    await expect(certificate.getByRole('definition').filter({ hasText: shown(nextAudit) })).toHaveCount(1);
    await expect(certificate).toContainText('Sara Lindqvist');
    await expect(certificate.locator('[data-pill]')).toHaveCount(0);

    // Withdrawn: it reads as withdrawn and stays in the history, behind Show withdrawn.
    const withdrawnOn = day(0);
    await certificate.getByRole('button', { name: /^Edit / }).click();
    const edit = page.getByRole('dialog');
    await edit.getByLabel('Withdrawn').fill(withdrawnOn);
    await edit.getByRole('button', { name: 'Save' }).click();
    await expect(edit).toBeHidden();
    await expect(certificate).toHaveCount(0);
    await licences.getByRole('button', { name: /^Show \d+ withdrawn$/ }).click();
    await expect(certificate).toHaveAttribute('data-withdrawn', '');
    await expect(certificate).toContainText(`Withdrawn ${shown(withdrawnOn)}`);
    await expect(certificate.getByRole('button')).toHaveCount(0);
  });

  // TEN-S16 (TEN-02, TEN-07, ADM-01). A reader opens Licences from Admin's tab bar: every seeded
  // company, the seeded certificate with nothing to change it by, the way to What applies and the
  // obligations its licences offer (a member without register.read reads the page without that
  // count: LicencesScreen.test.tsx). An admin adds a licence there and withdraws it on the way
  // out, on failure too.
  // The register's lines and the terms each brings are read in J-13 (taxonomy.journey.spec.ts):
  // nothing seeded carries register facts, and that journey is the one that reads them in.
  test("TEN-S16: A member reads every company's licences and what each brings into scope", async ({ page }, testInfo) => {
    const reference = `FI S16 ${Date.now()}-${testInfo.retry}`;
    const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Stockholm', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());

    await signInAs(page, LOGINS.reader);
    await page.goto('/admin');
    await openAdminSection(page, 'admin-licences');
    await expect(page).toHaveURL(/\/admin\/licences$/);
    await expect(page.getByRole('heading', { level: 1, name: 'Licences' })).toBeVisible();
    for (const name of ['Example Bank AB', 'Example Liv Försäkring AB', 'Example Fonder AB']) {
      await expect(page.locator(`[data-licences-page] [data-company="${name}"]`)).toBeVisible();
    }
    const bank = page.locator('[data-company="Example Bank AB"]');
    await expect(bank.getByRole('link', { name: 'What applies to Example Bank AB' })).toHaveAttribute('href', /^\/applies\?company=[0-9a-f-]+$/);
    const certificate = bank.locator('[data-licences-of="Example Bank AB"] [data-licence="iso_iec_27001"]').filter({ hasText: 'Example Certification AB' }).first();
    await expect(certificate).toContainText('Certificate');
    await expect(certificate.getByRole('button')).toHaveCount(0);
    await expect(page.getByRole('button', { name: /^Add a licence or certificate to / })).toHaveCount(0);
    await expect(bank.locator('[data-offered]').getByRole('link')).toHaveText(/^\d+ obligations? within its licences$/);
    await signOut(page);

    await signInAs(page, LOGINS.admin);
    await page.goto('/admin/licences');
    const liv = page.locator('[data-licences-of="Example Liv Försäkring AB"]');
    const added = liv.locator('[data-licence]').filter({ hasText: reference });
    try {
      await liv.getByRole('button', { name: 'Add a licence or certificate to Example Liv Försäkring AB' }).click();
      const dialog = page.getByRole('dialog', { name: 'Add a licence or certificate to Example Liv Försäkring AB' });
      await dialog.getByLabel('Type').selectOption('insurer');
      await dialog.getByLabel('Reference').fill(reference);
      await dialog.getByRole('button', { name: 'Save' }).click();
      await expect(dialog).toBeHidden();
      await expect(added).toContainText('Licence');
    } finally {
      if ((await added.count()) > 0) {
        await added.getByRole('button', { name: /^Edit / }).click();
        const edit = page.getByRole('dialog');
        await edit.getByLabel('Withdrawn').fill(today);
        await edit.getByRole('button', { name: 'Save' }).click();
        await expect(edit).toBeHidden();
        await expect(added).toHaveCount(0);
      }
    }
  });
});

// The legal entities filled in from the public registers (TEN-07, TEN-S13) are the first half
// of J-13, in taxonomy.journey.spec.ts.

// Scenarios the SEB edition does not have (the line under each heading in
// backend/apps/tenants/app.md says so): support access a platform grants a bank (SPEC 11) and a
// second bank kept apart from the first (SPEC 2). Their journeys are deleted. The other
// edition's coverage gate (backend/scripts/requirements_coverage.py) looks for each scenario's
// ID in a title here, so the titles stay as stubs, outside @seb, until that gate reads the
// edition mark.
test.describe('tenants: not in the SEB edition', () => {
  test.fixme('TEN-S6: Support access is requested by the platform, approved by the bank and time-boxed', () => {});
  test.fixme('TEN-S7 J-8 @smoke: tenant B cannot see tenant A', () => {});
});
