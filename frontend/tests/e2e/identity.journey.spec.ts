import type { APIRequestContext } from '@playwright/test';

import { allowAgentAccessStepUps, confirmWithPasskey, issueEntryKey, registerEntry, revokeEntry } from './support/agent-access-screens';
import { mintAgentKey, revokeAgentKey } from './support/agent-key';
import { expect, test } from './support/api-guard';
import { allowFreshContext, BACKEND_URL, LOGINS, notInThisEdition, restrictedScreen, signInAs } from './support/sign-in';

// identity: the @e2e scenarios from backend/apps/identity/app.md (playbook Appendix B).
// Each stays test.fixme until its chunk builds the journey; the scenario ID in
// the title is what scripts/requirements_coverage.py looks for. Never delete a
// stub: un-fixme it when the journey is real.

/** The tenant-local day (Europe/Stockholm) plus `days`, as YYYY-MM-DD. */
function stockholmDayPlus(days: number): string {
  const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Stockholm', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
  const date = new Date(`${today}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

test.describe('identity journeys', () => {
  test("ID-S11: A user sees and revokes their sessions", async ({ page, apiGuard, browser }) => {
    // pending: ID-S11 (ID-04) -> built in chunk 1
    allowFreshContext(apiGuard);
    await signInAs(page, LOGINS.owner);

    // The same person on a second device.
    const other = await browser.newContext();
    const otherPage = await other.newPage();
    try {
      await signInAs(otherPage, LOGINS.owner);

      // By identity, not by count: the case journeys sign the same person in on devices of
      // their own, in parallel. The second device's own session is its current one.
      await otherPage.goto('/me/sessions');
      const otherId = await otherPage.locator('[data-session-id][data-current]').getAttribute('data-session-id');
      await page.goto('/me/sessions');
      const theirs = page.locator(`[data-session-id="${otherId}"]`);
      await expect(theirs).toBeVisible();
      await expect(theirs).not.toHaveAttribute('data-current');
      await theirs.getByRole('button', { name: 'Sign out this device' }).click();
      await expect(theirs).toHaveCount(0);
      await expect(page.locator('[data-session-id][data-current]')).toHaveCount(1);

      // The other device's next request answers 401 and it lands on the public page.
      await otherPage.goto('/me/sessions');
      await expect(otherPage).toHaveURL(/\/welcome$/);
      await expect(otherPage.getByRole('heading', { level: 1, name: 'bleqq', exact: true })).toBeVisible();
    } finally {
      await other.close();
    }
  });

  test("ID-S14: A sensitive action without a fresh assertion answers step_up_required", async ({ page, apiGuard }) => {
    // pending: ID-S14 (ID-06, AC-ID3) -> built in chunk 1. Until sign-off exists the
    // sensitive action is a role change (playbook 4.2: role and permission changes).
    allowFreshContext(apiGuard);
    apiGuard.allow(/\/tenant\/members\/[^/]+$/, 403, 'the first role change answers step_up_required and opens the prompt');
    await signInAs(page, LOGINS.admin);
    await page.goto('/admin/members');
    const auditor = page.locator('label', { hasText: /^Auditor/ }).getByRole('checkbox');
    const prompt = page.getByRole('dialog', { name: 'Confirm with your passkey' });
    // The first answer to the restoring save: 200 proves the step-up above was still
    // fresh, so the second sensitive action needed no prompt.
    let restoreStatus: number | null = null;
    try {
      await page.locator('[data-member-id]', { hasText: LOGINS.contributor.email }).click();
      await expect(auditor).not.toBeChecked();
      await auditor.check();
      await page.getByRole('button', { name: 'Save', exact: true }).click();
      await expect(prompt).toBeVisible();
      await prompt.getByRole('button', { name: 'Use passkey' }).click();
      await expect(page.getByText('Saved.')).toBeVisible();
      await expect(auditor).toBeChecked();
    } finally {
      // Teardown that runs on failure too (playbook 8.3 rule 4): the contributor gets the
      // seeded roles back whatever happened above. Read from a fresh load of the member,
      // whose form renders only once the member is there, so the box shows the server.
      await page.goto('/admin/members');
      await page.locator('[data-member-id]', { hasText: LOGINS.contributor.email }).click();
      await expect(auditor).toBeVisible();
      if (await auditor.isChecked()) {
        await auditor.uncheck();
        const first = page.waitForResponse((r) => /\/tenant\/members\/[^/]+$/.test(r.url()) && r.request().method() === 'PATCH');
        await page.getByRole('button', { name: 'Save', exact: true }).click();
        restoreStatus = (await first).status();
        // Only on a failure path can the assertion have gone stale: then confirm again.
        if (restoreStatus === 403) await prompt.getByRole('button', { name: 'Use passkey' }).click();
        await expect(page.getByText('Saved.')).toBeVisible();
        await expect(auditor).not.toBeChecked();
      }
    }
    // Reached only when the journey passed: the restore went through without a prompt.
    expect(restoreStatus, 'the restoring save needed no second step-up').toBe(200);
  });

  test("ID-S18: Permissions are code and roles are rows", async ({ page, apiGuard }) => {
    // pending: ID-S18 (ID-09) -> built in chunk 1
    allowFreshContext(apiGuard);
    apiGuard.allow(/\/tenant\/roles$/, 403, 'creating a role answers step_up_required first and opens the prompt');
    await signInAs(page, LOGINS.admin);
    await page.goto('/admin/roles');
    await expect(page.locator('[data-role-key="admin"]')).toContainText('System role');

    await page.getByRole('button', { name: 'Create a role' }).click();
    const form = page.locator('[data-role-form]');
    await form.getByLabel('Key', { exact: true }).fill('legal-reviewer');
    await form.getByLabel('Label (English)').fill('Legal reviewer');
    await form.getByLabel('Label (Swedish)').fill('Juridisk granskare');
    await form.getByLabel('Usage note').fill('Reads cases and saves assessment input');
    await form.locator('label', { hasText: /^cases read/ }).getByRole('checkbox').check();
    await form.locator('label', { hasText: /^cases contribute/ }).getByRole('checkbox').check();
    await form.getByRole('button', { name: 'Create role' }).click();
    const prompt = page.getByRole('dialog', { name: 'Confirm with your passkey' });
    await expect(prompt).toBeVisible();
    await prompt.getByRole('button', { name: 'Use passkey' }).click();

    const row = page.locator('[data-role-key="legal-reviewer"]');
    await expect(row).toBeVisible();
    try {
      await expect(row).toContainText('Legal reviewer');
      await expect(row).toContainText('cases read');
      await expect(row).toContainText('cases contribute');
      await expect(row).not.toContainText('System role');

      // The new row labels the picker: no code names a role.
      await page.goto('/admin/members');
      await page.getByRole('button', { name: 'Invite a person' }).click();
      const dialog = page.getByRole('dialog', { name: 'Invite a person' });
      await expect(dialog.locator('label', { hasText: /^Legal reviewer/ })).toBeVisible();
      await dialog.getByRole('button', { name: 'Cancel' }).click();
    } finally {
      // Teardown that runs on failure too (playbook 8.3 rule 4): retire the role so
      // the seed's picture holds for a retry and the next journey. A retired role
      // leaves the list, which only holds roles that can still be granted.
      await page.goto('/admin/roles');
      await row.getByRole('button', { name: 'Retire' }).click();
      await row.getByRole('button', { name: 'Retire' }).click();
      await expect(row).toHaveCount(0);
    }
  });

  test("ID-S20: An API key is shown once, stored hashed and revocable", async ({ page, apiGuard }) => {
    // pending: ID-S20 (ID-10) -> built in chunk 1
    allowFreshContext(apiGuard);
    apiGuard.allow(/\/tenant\/api-keys$/, 403, 'creating a key answers step_up_required first and opens the prompt');
    await signInAs(page, LOGINS.admin);
    await page.goto('/admin/api-keys');
    await page.getByRole('button', { name: 'Create a key' }).click();
    const form = page.locator('[data-key-form]');
    // A bank's key is offered reads and proposals only: the watch writes belong
    // to the platform's own agents and are not on the form at all.
    await expect(form.locator('label', { hasText: /^proposals write/ })).toBeVisible();
    for (const platformOnly of [/^agent runs write/, /^sources write/, /^changes write/]) {
      await expect(form.locator('label', { hasText: platformOnly })).toHaveCount(0);
    }
    await form.getByLabel('Name', { exact: true }).fill('GRC export sync');
    await form.locator('label', { hasText: /^tenant read/ }).getByRole('checkbox').check();
    await form.locator('label', { hasText: /^search read/ }).getByRole('checkbox').check();
    // The key this run created, pinned by id: a revoked key stays listed, so an earlier
    // attempt's row with the same name must not match (playbook 8.3 rule 4).
    const created = page.waitForResponse((r) => r.url().endsWith('/api/v1/tenant/api-keys') && r.request().method() === 'POST' && r.ok());
    await form.getByRole('button', { name: 'Create key' }).click();
    const prompt = page.getByRole('dialog', { name: 'Confirm with your passkey' });
    await expect(prompt).toBeVisible();
    await prompt.getByRole('button', { name: 'Use passkey' }).click();
    const { id: keyId } = (await (await created).json()) as { id: string };
    const row = page.locator(`[data-key-id="${keyId}"]`);

    try {
      const panel = page.locator('[data-new-key]');
      await expect(panel.getByRole('heading', { name: 'Copy your new key now' })).toBeVisible();
      const plain = (await panel.locator('[data-plain-key]').textContent())?.trim() ?? '';
      expect(plain).toMatch(/^cw_/);
      await expect(row).toContainText('GRC export sync');
      await expect(row).toContainText('tenant read');
      await expect(row).toContainText('search read');
      await expect(row).not.toContainText(plain);

      // Never again: a reload shows the prefix only.
      await page.reload();
      await expect(row).toBeVisible();
      await expect(page.locator('[data-new-key]')).toHaveCount(0);
      await expect(page.getByText(plain)).toHaveCount(0);

      await row.getByRole('button', { name: 'Revoke' }).click();
      await page.getByRole('dialog', { name: 'Revoke GRC export sync?' }).getByRole('button', { name: 'Revoke key' }).click();
      await expect(row).toContainText('Key revoked.');
      await expect(row).toContainText('Revoked');
      await expect(row.getByRole('button', { name: 'Revoke' })).toHaveCount(0);
    } finally {
      // Teardown that runs on failure too: a live key never outlives the attempt.
      await page.goto('/admin/api-keys');
      await expect(row).toBeVisible();
      if ((await row.getByRole('button', { name: 'Revoke' }).count()) > 0) {
        await row.getByRole('button', { name: 'Revoke' }).click();
        await page.getByRole('dialog').getByRole('button', { name: 'Revoke key' }).click();
        await expect(row).toContainText('Revoked');
      }
    }
  });

  test("ID-S20: An agent key is shown once in the console and is bound to its agent", async ({ page, apiGuard }) => {
    // ID-10, AGT-01: a platform administrator mints a key bound to the watch
    // sweeper through the console's own form, behind a passkey step-up.
    const stepUp = page.waitForResponse((r) => r.url().endsWith('/api/v1/agent-keys') && r.request().method() === 'POST' && r.status() === 403);
    const { id, plainKey } = await mintAgentKey(page, apiGuard, { name: `ID-S20 sweeper ${Date.now()}`, agent: 'watch-sweeper', scopes: ['agent-runs:write', 'sources:write'] });
    const row = page.locator(`[data-agent-key-id="${id}"]`);

    try {
      expect(((await (await stepUp).json()) as { code: string }).code).toBe('step_up_required');
      await expect(row).toContainText('watch-sweeper');
      await expect(row).toContainText('agent runs write');
      await expect(row).toContainText('sources write');
      await expect(row).toContainText(`Key ${plainKey.split('_')[1]}`);
      await expect(row).not.toContainText(plainKey);

      // Never again: a reload shows the prefix only.
      await page.reload();
      await expect(row).toBeVisible();
      await expect(page.locator('[data-new-key]')).toHaveCount(0);
      await expect(page.getByText(plainKey)).toHaveCount(0);

      await revokeAgentKey(page, id);
      await expect(row.getByRole('button', { name: 'Revoke' })).toHaveCount(0);
    } finally {
      // Teardown that runs on failure too: a live key never outlives the attempt.
      await revokeAgentKey(page, id);
    }
  });

  test("ID-S26: A denied request answers a structured 403 the UI renders as is", async ({ page, apiGuard }) => {
    // pending: ID-S26 (ID-09) -> built in chunk 1
    allowFreshContext(apiGuard);
    apiGuard.allow(/\/api\/v1\/tenant$/, 403, 'a reader may not change the profile (permission_denied)');
    await signInAs(page, LOGINS.reader);
    // The client gate: the missing grant in plain words, before any call.
    await page.goto('/admin/members');
    await expect(restrictedScreen(page)).toContainText('Needs members manage');
    // The server's 403: rendered as is where the write happened.
    await page.goto('/admin/organisation');
    await expect(page.getByRole('heading', { level: 1, name: 'Organisation' })).toBeVisible();
    await page.getByRole('button', { name: 'Save' }).click();
    const alert = page.locator('[data-problem-code="permission_denied"]');
    await expect(alert).toBeVisible();
    await expect(alert).toContainText('Needs security manage');
  });

  test("ACC-S3: A service key acts as the entry and a personal token acts as the person", async ({ page, browser, playwright, apiGuard }, testInfo) => {
    // ACC-03: an administrator issues an entry's service key, a compliance officer mints a
    // personal token that reads as them, each is used and logged with its own method, the
    // administrator sees both with their kind and who each reads as, and revokes the token.
    test.setTimeout(180_000);
    allowFreshContext(apiGuard);
    allowAgentAccessStepUps(apiGuard);
    apiGuard.allow(/\/api\/v1\/me\/tokens$/, 403, 'minting a token answers step_up_required first and opens the prompt');
    const attempt = `${Date.now()}`;
    const entryName = `ACC-S3 order router ${attempt}`;
    const tokenName = `ACC-S3 laptop ${attempt}`;
    let entryId: string | null = null;
    let tokenId: string | null = null;
    const agents: APIRequestContext[] = [];
    const callWith = async (plainKey: string): Promise<APIRequestContext> => {
      const agent = await playwright.request.newContext({ baseURL: BACKEND_URL, extraHTTPHeaders: { 'X-API-Key': plainKey } });
      agents.push(agent);
      return agent;
    };

    // The administrator works on this page, the member in a context of their own.
    await signInAs(page, LOGINS.admin);
    const member = await browser.newContext({ baseURL: testInfo.project.use.baseURL });
    const memberPage = await member.newPage();
    apiGuard.watch(memberPage);

    try {
      // The administrator issues the entry's service key behind a passkey.
      entryId = await registerEntry(page, entryName);
      const serviceKey = await issueEntryKey(page, entryId, { name: `${entryName} CI`, scopes: ['library:read'] });

      // The member mints a token with a passkey; it shows once, with its expiry.
      await signInAs(memberPage, notInThisEdition('tokens'));
      await memberPage.goto('/me/tokens');
      await memberPage.getByRole('button', { name: 'Create a token' }).first().click();
      const form = memberPage.locator('[data-token-form]');
      await form.getByLabel('Name', { exact: true }).fill(tokenName);
      await form.getByLabel(/^library read/).check();
      await form.getByLabel('Expires', { exact: true }).fill(stockholmDayPlus(30));
      const minted = memberPage.waitForResponse((r) => r.url().endsWith('/api/v1/me/tokens') && r.request().method() === 'POST' && r.status() === 201);
      await form.getByRole('button', { name: 'Create token' }).click();
      const panel = memberPage.locator('[data-new-key]');
      await confirmWithPasskey(memberPage, panel);
      tokenId = ((await (await minted).json()) as { id: string }).id;
      await expect(panel.getByRole('heading', { name: 'Copy your token now' })).toBeVisible();
      const plainToken = (await panel.locator('[data-plain-key]').textContent())?.trim() ?? '';
      expect(plainToken).toMatch(/^cw_/);
      await panel.getByRole('button', { name: 'Done' }).click();
      const tokenRow = memberPage.locator(`[data-token-id="${tokenId}"]`);
      await expect(tokenRow).toContainText(tokenName);
      await expect(tokenRow).toContainText('reads as me');
      await expect(tokenRow).toContainText('library read');

      // Never again: the member's list holds their token by its prefix only.
      await memberPage.reload();
      await expect(tokenRow).toBeVisible();
      await expect(memberPage.getByText(plainToken)).toHaveCount(0);

      // Both credentials read the library: the key as its entry, the token as its person.
      const asEntry = await callWith(serviceKey);
      const asMember = await callWith(plainToken);
      expect((await asEntry.get('/api/v1/obligations', { params: { limit: 1 } })).status()).toBe(200);
      expect((await asMember.get('/api/v1/obligations', { params: { limit: 1 } })).status()).toBe(200);

      // Each use is in the security log with its own method.
      await page.goto('/admin/security-log');
      const tokenUse = page.locator('[data-event="token_used"]', { hasText: notInThisEdition('tokens') }).first();
      await expect(tokenUse).toContainText('Token used');
      await expect(tokenUse).toContainText('Personal access token');
      await expect(page.locator('[data-event="key_used"]').first()).toContainText('API key');

      // The administrator sees both, with their kind and who each reads as.
      await page.goto('/admin/api-keys');
      const tokenListed = page.locator(`[data-key-id="${tokenId}"]`);
      await expect(tokenListed).toContainText('Personal');
      await expect(tokenListed).toContainText('Acts as Elsa Hansson');
      const keyListed = page.locator('[data-key-kind="service"]', { hasText: `${entryName} CI` });
      await expect(keyListed).toContainText('Service');
      await expect(keyListed).toContainText(`Reads as ${entryName}`);

      // Revoking the token needs no passkey; its next request answers 401.
      await tokenListed.getByRole('button', { name: 'Revoke' }).click();
      const confirm = page.getByRole('dialog', { name: `Revoke Elsa Hansson's token "${tokenName}"?` });
      await confirm.getByRole('button', { name: 'Revoke token' }).click();
      await expect(tokenListed.getByText('Token revoked.')).toBeVisible();
      await expect(tokenListed).toContainText('Revoked');
      expect((await asMember.get('/api/v1/obligations', { params: { limit: 1 } })).status()).toBe(401);
      await page.goto('/admin/security-log');
      // The revocation is logged as a token's, under the administrator who revoked it.
      await expect(page.locator('[data-event="token_revoked"]', { hasText: LOGINS.admin.email }).first()).toContainText('Personal access token');

      // The member sees it revoked on their own list.
      await memberPage.reload();
      await expect(tokenRow).toContainText('Revoked');
      await expect(tokenRow.getByRole('button', { name: 'Revoke' })).toHaveCount(0);
    } finally {
      // Teardown that runs on failure too: no credential of this attempt stays live.
      await Promise.all(agents.map((agent) => agent.dispose()));
      if (tokenId !== null) {
        await page.goto('/admin/api-keys');
        const row = page.locator(`[data-key-id="${tokenId}"]`);
        await expect(row).toBeVisible();
        if ((await row.getByRole('button', { name: 'Revoke' }).count()) > 0) {
          await row.getByRole('button', { name: 'Revoke' }).click();
          await page.getByRole('dialog').getByRole('button', { name: 'Revoke token' }).click();
          await expect(row.getByText('Token revoked.')).toBeVisible();
        }
      }
      if (entryId !== null) await revokeEntry(page, entryId);
      await member.close();
    }
  });

  test("ACC-S3: A member without tokens.create is told why and mints nothing", async ({ page, apiGuard }) => {
    // ACC-03: the page is every member's own; without the permission it lists what they
    // hold, offers no Create, and says which permission creating needs.
    allowFreshContext(apiGuard);
    await signInAs(page, LOGINS.reader);
    await page.goto('/me/tokens');
    await expect(page.getByRole('heading', { level: 1, name: 'My access tokens' })).toBeVisible();
    await expect(page.getByText('Creating tokens needs tokens create, which your role does not include. Ask your administrator if you need one.').first()).toBeVisible();
    await expect(page.getByRole('button', { name: 'Create a token' })).toHaveCount(0);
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
