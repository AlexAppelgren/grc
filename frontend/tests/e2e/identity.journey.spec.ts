import { allowAgentAccessStepUps, openEntry, registerEntry, registerEntryIdentity, revokeEntry } from './support/agent-access-screens';
import type { Locator } from '@playwright/test';

import { expect, test } from './support/api-guard';
import { allowStepUp, chooseFromAccountMenu, LOGINS, restrictedScreen, signInAs, stepUp, stepUpIfAsked } from './support/sign-in';

// identity: the @e2e scenarios from backend/apps/identity/app.md, on the SEB edition's stack.
// A person signs in with Entra ID and a step-up is a fresh sign-in there, so the steps about
// a passkey, an emailed code, an invitation, an API key and a personal token are gone
// (the "SEB edition reads" line under each heading says how the scenario reads now). The
// sign-in itself, its refusals, the step-up window and signing out are in
// seb-identity.journey.spec.ts.
//
// A machine reads with a token its own platform signed. The stack accepts none (neither
// MACHINE_AUDIENCE nor ENTRA_API_AUDIENCE is set by support/start-backend-seb.sh, and the
// stand-in identity provider's client tokens carry no application id), so what a machine's
// call does (last use, 401 after a revocation, the row in the access log) stays with the
// .NET tests of ID-S20, ID-S50, ID-S51 and ACC-S3. The journeys prove what a person sees.

/** A custom role the seed holds (Seed/E2ESeed.Admin.cs): it grants nothing an administrator lacks. */
const CUSTOM_ROLE = 'Sanctions lead';

/** Choose an agent in the console's form by its key: the option also names its released version. */
async function chooseAgent(form: Locator, key: string): Promise<void> {
  const select = form.getByLabel('Agent', { exact: true });
  const value = await select.locator('option', { hasText: new RegExp(`^${key} v\\d+$`) }).getAttribute('value');
  await select.selectOption(value ?? '');
}

test.describe('identity journeys @seb', () => {
  test("ID-S11: A user sees and revokes their sessions", async ({ page, apiGuard, browser }) => {
    await signInAs(page, LOGINS.owner);

    // The same person on a second device.
    const other = await browser.newContext();
    const otherPage = await other.newPage();
    apiGuard.watch(otherPage);
    try {
      await signInAs(otherPage, LOGINS.owner);

      // By identity, not by count: other journeys sign the same person in on devices of
      // their own, in parallel. The second device's own session is its current one.
      await otherPage.goto('/me/sessions');
      const otherId = await otherPage.locator('[data-session-id][data-current]').getAttribute('data-session-id');
      await page.goto('/me/sessions');
      const theirs = page.locator(`[data-session-id="${otherId}"]`);
      await expect(theirs).toBeVisible();
      await expect(theirs).not.toHaveAttribute('data-current');
      // Each is listed with its device, when it signed in and when it was last seen.
      await expect(theirs).toContainText(/Signed in .+Last seen /s);
      await theirs.getByRole('button', { name: 'Sign out this device' }).click();
      await expect(theirs).toHaveCount(0);
      await expect(page.locator('[data-session-id][data-current]')).toHaveCount(1);

      // The other device's next request answers 401, because there is no refresh call, and
      // it lands on the sign-in screen with the page it was on.
      apiGuard.allow(/\/api\/v1\/(me|auth\/sessions)$/, 401, 'the session was ended from another device');
      await otherPage.goto('/me/sessions');
      await expect(otherPage).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('returnTo') === '/me/sessions');
      await expect(otherPage.getByRole('link', { name: 'Sign in with Entra ID' })).toBeVisible();
    } finally {
      await other.close();
    }
  });

  test("ID-S14: A sensitive action without a fresh assertion answers step_up_required", async ({ page, apiGuard }) => {
    // The sensitive action is a role change (playbook 4.2: role and permission changes). A
    // system role comes from Entra ID, so the role an administrator gives is a custom one.
    allowStepUp(apiGuard, /\/tenant\/members\/[^/]+$/);
    await signInAs(page, LOGINS.admin, '/admin/members');
    const custom = page.locator('label', { hasText: new RegExp(`^${CUSTOM_ROLE}`) }).getByRole('checkbox');
    const isRoleChange = (url: string, method: string) => /\/tenant\/members\/[^/]+$/.test(new URL(url).pathname) && method === 'PATCH';
    // The first answer to the restoring save: 200 proves the step-up above was still
    // fresh, so the second sensitive action needed no prompt.
    let restoreStatus: number | null = null;
    try {
      await page.locator('[data-member-id]', { hasText: LOGINS.awayApprover.email }).click();
      await expect(custom).not.toBeChecked();
      await custom.check();
      const refused = page.waitForResponse((r) => isRoleChange(r.url(), r.request().method()));
      await page.getByRole('button', { name: 'Save', exact: true }).click();
      const first = await refused;
      expect([first.status(), ((await first.json()) as { code: string }).code]).toEqual([403, 'step_up_required']);
      // The screen opens the Entra ID step-up and retries after the fresh sign-in.
      await stepUp(page, LOGINS.admin);
      await expect(page.getByText('Saved.')).toBeVisible();
      await expect(custom).toBeChecked();
    } finally {
      // Teardown that runs on failure too: the member gets the seeded roles back whatever
      // happened above. Read from a fresh load of the member, whose form renders only once
      // the member is there, so the box shows the server.
      await page.goto('/admin/members');
      await page.locator('[data-member-id]', { hasText: LOGINS.awayApprover.email }).click();
      await expect(custom).toBeVisible();
      if (await custom.isChecked()) {
        await custom.uncheck();
        const first = page.waitForResponse((r) => isRoleChange(r.url(), r.request().method()));
        await page.getByRole('button', { name: 'Save', exact: true }).click();
        restoreStatus = (await first).status();
        // Only on a failure path can the step-up have gone stale: then confirm again.
        await stepUpIfAsked(page, LOGINS.admin, page.getByText('Saved.'));
        await expect(custom).not.toBeChecked();
      }
    }
    // Reached only when the journey passed: the restore went through without a prompt.
    expect(restoreStatus, 'the restoring save needed no second step-up').toBe(200);
  });

  test("ID-S18: Permissions are code and roles are rows", async ({ page, apiGuard }, testInfo) => {
    // A role's key is never used twice, a retired one included, so each run names its own.
    const run = `${Date.now().toString(36)}-${testInfo.retry}`;
    const key = `legal-reviewer-${run}`;
    const label = `Legal reviewer ${run}`;
    allowStepUp(apiGuard, /\/tenant\/roles$/);
    await signInAs(page, LOGINS.admin, '/admin/roles');
    await expect(page.locator('[data-role-key="admin"]')).toContainText('System role');

    await page.getByRole('button', { name: 'Create a role' }).click();
    const form = page.locator('[data-role-form]');
    await form.getByLabel('Key', { exact: true }).fill(key);
    await form.getByLabel('Label (English)').fill(label);
    await form.getByLabel('Label (Swedish)').fill(`Juridisk granskare ${run}`);
    await form.getByLabel('Usage note').fill('Reads cases and saves assessment input');
    await form.locator('label', { hasText: /^cases read/ }).getByRole('checkbox').check();
    await form.locator('label', { hasText: /^cases contribute/ }).getByRole('checkbox').check();
    await form.getByRole('button', { name: 'Create role' }).click();
    await stepUp(page, LOGINS.admin);

    const row = page.locator(`[data-role-key="${key}"]`);
    await expect(row).toBeVisible();
    try {
      await expect(row).toContainText(label);
      await expect(row).toContainText('cases read');
      await expect(row).toContainText('cases contribute');
      await expect(row).not.toContainText('System role');

      // The new row labels the picker on a member: no code names a role.
      await page.goto('/admin/members');
      await page.locator('[data-member-id]', { hasText: LOGINS.reader.email }).click();
      await expect(page.locator('label', { hasText: new RegExp(`^${label}`) }).getByRole('checkbox')).not.toBeChecked();
    } finally {
      // Teardown that runs on failure too (playbook 8.3 rule 4): retire the role so the
      // seed's picture holds for the next journey. A retired role leaves the list, which
      // only holds roles that can still be granted.
      await page.goto('/admin/roles');
      await row.getByRole('button', { name: 'Retire' }).click();
      await row.getByRole('button', { name: 'Retire' }).click();
      await expect(row).toHaveCount(0);
    }
  });

  test("ID-S20: An API key is shown once, stored hashed and revocable", async ({ page, apiGuard }, testInfo) => {
    // As the edition reads it: no key exists. An administrator registers the identity an
    // agent of ours already has, with a fresh Entra ID sign-in; the row holds the identity,
    // its scopes and its last use and no secret; the security log records the registering
    // and the revoking.
    test.slow();
    allowAgentAccessStepUps(apiGuard);
    const run = `${Date.now()}-${testInfo.retry}`;
    const entryName = `ID-S20 supplier review ${run}`;
    const identityName = `ID-S20 runner ${run}`;
    // An Entra ID application is named by its client id.
    const applicationId = crypto.randomUUID();
    // A second earlier than now: the log's times are whole milliseconds of the server's clock.
    const startedAt = Date.now() - 1000;
    await signInAs(page, LOGINS.admin);
    const entryId = await registerEntry(page, LOGINS.admin, entryName);
    try {
      const principalId = await registerEntryIdentity(page, LOGINS.admin, entryId, { name: identityName, issuer: 'entra', subject: applicationId, scopes: ['library:read'] });
      const row = page.locator(`[data-identities] [data-principal-id="${principalId}"]`);
      await expect(row).toContainText(identityName);
      await expect(row).toContainText(applicationId);
      await expect(row.locator('[data-pill]')).toHaveText(['Never used', 'Entra ID', 'library read']);
      // Nothing secret was made: no one-time panel, here or after a reload.
      await expect(page.locator('[data-new-key], [data-plain-key]')).toHaveCount(0);
      await page.reload();
      await expect(row).toContainText(applicationId);
      await expect(page.locator('[data-new-key], [data-plain-key]')).toHaveCount(0);

      // An identity registered once is not registered twice.
      apiGuard.allow(new RegExp(`/api/v1/agent-access/${entryId}/principals$`), 409, 'the identity is already registered');
      const identities = page.locator('[data-identities]');
      await identities.getByRole('button', { name: 'Register an identity' }).click();
      const again = page.getByRole('dialog', { name: `Register an identity for ${entryName}` });
      await again.getByLabel('Name', { exact: true }).fill(`${identityName} again`);
      await again.getByLabel('Issued by').selectOption('entra');
      await again.getByLabel('Application (client) ID').fill(applicationId);
      await again.getByLabel(/^library read/).check();
      await again.getByRole('button', { name: 'Register', exact: true }).click();
      await expect(again.getByText('That identity is already registered. Revoke it where it is, or use another.')).toBeVisible();
      await again.getByRole('button', { name: 'Cancel' }).click();

      // Revoked: it stays listed as revoked and offers nothing more.
      await row.getByRole('button', { name: 'Revoke' }).click();
      const confirm = page.getByRole('dialog', { name: `Revoke ${identityName}?` });
      await confirm.getByRole('button', { name: 'Revoke identity' }).click();
      await stepUpIfAsked(page, LOGINS.admin, row.locator('[data-pill]', { hasText: /^Revoked$/ }));
      await expect(row.getByRole('button', { name: 'Revoke' })).toHaveCount(0);

      // The security log records both under the administrator who did it, with the
      // platform that issued the identity. No other journey registers an Entra ID
      // application, so the newest such row is this attempt's: its time says so.
      await page.goto('/admin/security-log');
      const log = page.locator('[data-security-log]');
      for (const [event, label] of [['principal_registered', 'Machine identity registered'], ['principal_revoked', 'Machine identity revoked']] as const) {
        const logged = log.locator(`[data-event="${event}"][data-success="true"]`).filter({ hasText: LOGINS.admin.email }).filter({ hasText: 'Entra ID' }).first();
        await expect(logged).toContainText(label);
        const at = await logged.locator('time').getAttribute('datetime');
        expect(new Date(at ?? '').getTime(), `${event} was logged during this attempt`).toBeGreaterThanOrEqual(startedAt);
      }
    } finally {
      // Teardown that runs on failure too: no live identity outlives the attempt.
      await revokeEntry(page, LOGINS.admin, entryId);
    }
  });

  test("ID-S20: The console lists the agents' identities and refuses one for an agent the administrator cannot bind", async ({ page, apiGuard }, testInfo) => {
    // ID-10, AGT-01: the console lists the identity each agent runs as, with the platform
    // that issued it and its scopes, and no secret. An administrator of the organisation
    // registers one for an agent the organisation runs itself, and only while that agent is
    // switched on; an agent of the library team is the library team's to give an identity.
    // The seeded agents of the organisation are switched off and their state belongs to the
    // agents journeys, so a registration that goes through is proved on an entry (above and
    // in seb-agent-identities), and the scopes a kind may not hold stay with the .NET tests.
    const PRINCIPALS = /\/api\/v1\/agent-principals$/;
    allowStepUp(apiGuard, PRINCIPALS);
    const run = `${Date.now()}-${testInfo.retry}`;
    await signInAs(page, LOGINS.admin, '/console/agent-identities');
    await expect(page.getByRole('heading', { level: 1, name: 'Agent identities' })).toBeVisible();

    // The seeded identities of the library team's agents: who they are, never a secret.
    const sweeper = page.locator('[data-principal-id]', { hasText: 'Watch sweeper (E2E)' });
    await expect(sweeper).toContainText('e2e-watch-sweeper');
    await expect(sweeper).toContainText('watch-sweeper');
    await expect(sweeper.locator('[data-pill]')).toContainText(['Never used', 'Google', 'agent runs write', 'changes write', 'library read', 'sources write']);
    await expect(page.locator('[data-new-key], [data-plain-key]')).toHaveCount(0);

    // An agent of the organisation that is switched off: nothing can run as it.
    apiGuard.allow(PRINCIPALS, 422, 'the agent is switched off, so no identity is bound to it (agent_inactive)');
    await page.getByRole('button', { name: 'Register an identity' }).click();
    const form = page.getByRole('dialog', { name: 'Register an agent identity' });
    await form.getByLabel('Name', { exact: true }).fill(`ID-S20 source watch ${run}`);
    await expect(form.getByLabel('Issued by')).toHaveValue('google');
    await form.getByLabel('Service account email').fill(`source-watch-${run}@seb-agents.iam.gserviceaccount.com`);
    await chooseAgent(form, 'tenant-source-watch');
    await form.getByLabel(/^agent runs write/).check();
    const refused = page.waitForResponse((r) => new URL(r.url()).pathname === '/api/v1/agent-principals' && r.request().method() === 'POST' && r.status() === 422);
    await form.getByRole('button', { name: 'Register', exact: true }).click();
    // Registering is a sensitive action: the fresh sign-in comes before the answer.
    await stepUp(page, LOGINS.admin);
    expect(((await (await refused).json()) as { code: string }).code).toBe('agent_inactive');
    await expect(form.getByText('That agent is retired or switched off, so nothing can run as it.')).toBeVisible();

    // An agent of the library team: the administrator is told whose it is, and no
    // permission is named.
    apiGuard.allow(PRINCIPALS, 403, "a library team agent's identity is the library team's to give");
    await form.getByLabel('Name', { exact: true }).fill(`ID-S20 sweeper ${run}`);
    await form.getByLabel('Service account email').fill(`sweeper-${run}@seb-agents.iam.gserviceaccount.com`);
    await chooseAgent(form, 'watch-sweeper');
    await form.getByRole('button', { name: 'Register', exact: true }).click();
    await expect(
      form.getByText('This agent is run by the library team, and only the people who look after the library team’s agents register or revoke its identities. Ask one of them to do this.'),
    ).toBeVisible();
    await expect(form).not.toContainText('agent definitions manage');
    await form.getByRole('button', { name: 'Cancel' }).click();
    // Nothing was registered by either attempt.
    await expect(page.locator('[data-principal-id]', { hasText: run })).toHaveCount(0);
  });

  test("ID-S26: A denied request answers a structured 403 the UI renders as is", async ({ page, apiGuard }) => {
    apiGuard.allow(/\/api\/v1\/tenant$/, 403, 'a reader may not change the profile (permission_denied)');
    await signInAs(page, LOGINS.reader);
    // The client gate: the missing grant in plain words, before any call.
    await page.goto('/admin/members');
    await expect(restrictedScreen(page)).toContainText('Needs members manage');
    // The server's 403: rendered as is where the write happened.
    await page.goto('/admin/organisation');
    await expect(page.getByRole('heading', { level: 1, name: 'Organisation' })).toBeVisible();
    const refused = page.waitForResponse((r) => new URL(r.url()).pathname === '/api/v1/tenant' && r.request().method() === 'PATCH');
    await page.getByRole('button', { name: 'Save' }).click();
    expect(await (await refused).json()).toMatchObject({ status: 403, code: 'permission_denied', requiredPermission: 'security.manage' });
    const alert = page.locator('[data-problem-code="permission_denied"]');
    await expect(alert).toBeVisible();
    await expect(alert).toContainText('Needs security manage');
  });

  test("ACC-S3: A service key acts as the entry and a personal token acts as the person", async ({ page, apiGuard }, testInfo) => {
    // As the edition reads it: the entry's identity acts as the entry, and nothing is
    // minted, shown once or listed. The administrator registers the entry and the identity
    // it runs as; the entry's page says what reads as it and keeps its access log, and no
    // screen lists keys or tokens. That a call is logged under the entry, and that a
    // person's own Entra ID token reads as the person and only reads, is the .NET tests'
    // (see the note at the top of this file).
    test.slow();
    allowAgentAccessStepUps(apiGuard);
    const run = `${Date.now()}-${testInfo.retry}`;
    const entryName = `ACC-S3 order router ${run}`;
    const serviceAccount = `order-router-${run}@seb-agents.iam.gserviceaccount.com`;
    await signInAs(page, LOGINS.admin);
    const entryId = await registerEntry(page, LOGINS.admin, entryName);
    try {
      const principalId = await registerEntryIdentity(page, LOGINS.admin, entryId, { name: `${entryName} CI`, issuer: 'google', subject: serviceAccount, scopes: ['library:read'] });
      await openEntry(page, entryId);
      await expect(page.getByRole('heading', { level: 1, name: entryName })).toBeVisible();
      const identity = page.locator(`[data-identities] [data-principal-id="${principalId}"]`);
      await expect(identity).toContainText(serviceAccount);
      await expect(identity.locator('[data-pill]')).toHaveText(['Never used', 'Google', 'library read']);
      await expect(identity).toContainText(`by ${LOGINS.admin.name}`);
      // Its calls are logged under the entry, on the entry's own page.
      const log = page.locator('[data-access-log]');
      await expect(log.getByRole('heading', { name: 'No calls yet' })).toBeVisible();
      await expect(log).toContainText('Calls appear here once the agent reads with one of its identities.');

      // No keys page: Admin lists none, and its old address is nothing here.
      await page.goto('/admin');
      await expect(page.locator('[data-admin-sections]').first()).toBeVisible();
      await expect(page.locator('[data-admin-sections~="admin-api-keys"]')).toHaveCount(0);
      await page.goto('/admin/api-keys');
      await expect(page.getByRole('heading', { level: 1, name: 'Not found' })).toBeVisible();
    } finally {
      // Teardown that runs on failure too: no identity of this attempt stays live.
      await revokeEntry(page, LOGINS.admin, entryId);
    }
  });

  test("ACC-S3: Nobody mints a token: a member's account has no tokens page", async ({ page }) => {
    // ACC-03 as amended: there is no tokens.create permission and nothing to list. A
    // person's own tools use the Entra ID token the person already has.
    await signInAs(page, LOGINS.reader);
    await page.locator('[data-who-panel]').getByRole('button', { name: /, account menu$/ }).click();
    const menu = page.getByRole('menu');
    await expect(menu.getByRole('menuitem', { name: 'My sessions' })).toBeVisible();
    await expect(menu.getByRole('menuitem', { name: /token/i })).toHaveCount(0);
    await expect(menu.getByRole('menuitem', { name: /passkey/i })).toHaveCount(0);
    await page.keyboard.press('Escape');
    await page.goto('/me/tokens');
    await expect(page.getByRole('heading', { level: 1, name: 'Not found' })).toBeVisible();
    await chooseFromAccountMenu(page, 'My sessions');
    await expect(page).toHaveURL(/\/me\/sessions$/);
  });
});

// Scenarios the SEB edition does not have (the line under each heading in
// backend/apps/identity/app.md says so): passkeys, emailed codes, invitations, the switch
// between a bank and the console, a new device let in with a code. Their journeys are
// deleted. The other edition's coverage gate (backend/scripts/requirements_coverage.py) looks
// for each scenario's ID in a title here, so the titles stay as stubs, outside @seb, until
// that gate reads the edition mark.
test.describe('identity: not in the SEB edition', () => {
  test.fixme('ID-S4: The enrolment session reaches only passkey registration and GET /me', () => {});
  test.fixme('ID-S5: The first passkey activates the account and asks for a second one', () => {});
  test.fixme('ID-S6: A code request for an enrolled account looks normal and sends nothing', () => {});
  test.fixme('ID-S8: Passkey sign-in issues a session', () => {});
  test.fixme('ID-S10: A user adds and renames passkeys and can never remove the last one', () => {});
  test.fixme('ID-S12: A tenant admin re-issues enrolment behind step-up', () => {});
  test.fixme('ID-S25 J-1: invitation to passkey sign-in', () => {});
  test.fixme('ID-S34: A person who works in a bank and the console switches between them with a passkey', () => {});
  test.fixme('ID-S37: The bank sees a member who is platform staff', () => {});
  test.fixme('ID-S39: A person who already holds a passkey joins a bank that invited them', () => {});
  test.fixme('ID-S40: A person lets a new device in with the code it shows and their passkey', () => {});
});
