import { seededId } from './support/agent-console';
import { expect, test } from './support/api-guard';
import { allowStepUp, LOGINS, signInAs, stepUp, stepUpIfAsked } from './support/sign-in';

// SEB edition: an agent the organisation runs itself reads as a workload
// identity it already has, a Google service account or an Entra ID
// application, which an administrator registers on its agent access entry
// and can revoke (docs/seb/SPEC.md; ACC-01, ACC-03 as amended). Nothing
// secret is made or shown. Tagged @seb: it runs only on the SEB stack, the
// .NET API with its E2E seed and a mock OpenID Connect server in Entra ID's
// place (support/entra.ts). Every sign-in, the step-up included, goes through
// the identity provider's page; no token or cookie is set by hand.

const ACCESS = '/api/v1/agent-access';
const PRINCIPALS = '/api/v1/agent-principals';
// The library team's identity for the sweeper (Seed/E2ESeed.Agents.cs, SweeperIdentity).
const SWEEPER_IDENTITY = 'Watch sweeper on Agent Runtime';
const LIBRARY_TEAM_AGENT = 'This agent is run by the library team, and only the people who look after the library team’s agents register or revoke its identities. Ask one of them to do this.';

test.describe('SEB agent identities @seb', () => {
  test('ACC-S1 an administrator registers an identity for their own agent, sees it listed, and revokes it', async ({ page, apiGuard }) => {
    await signInAs(page, LOGINS.admin, '/admin/agents/access');

    // Registering the agent is guarded: the first answer asks for a fresh sign-in.
    allowStepUp(apiGuard, new RegExp(`${ACCESS}$`));
    const entryName = `Supplier review ${Date.now()}`;
    const createdEntry = page.waitForResponse((r) => r.url().endsWith(ACCESS) && r.request().method() === 'POST' && r.status() === 201);
    await page.getByRole('button', { name: 'Register an agent' }).click();
    const entryForm = page.getByRole('dialog', { name: 'Register an agent' });
    await entryForm.getByLabel('Name').fill(entryName);
    await entryForm.getByLabel('Purpose').fill('Checks what applies to a supplier before we sign.');
    await entryForm.getByLabel('Owned by').selectOption({ label: 'Retail compliance' });
    await entryForm.getByRole('button', { name: 'Register' }).click();

    await stepUp(page, LOGINS.admin);
    const entryId = ((await (await createdEntry).json()) as { id: string }).id;

    try {
      await expect(page.getByText('Registered. Register the identity it runs as so it can read.')).toBeVisible();
      await page.getByRole('link', { name: entryName }).click();
      await expect(page).toHaveURL((url) => url.pathname === `/admin/agents/access/${entryId}`);
      const identities = page.locator('[data-identities]');
      await expect(identities.getByText('No identities yet. Register the one the agent runs as so it can read.')).toBeVisible();

      // The sign-in is still fresh, so registering the identity asks for nothing more.
      const serviceAccount = `supplier-review-${Date.now()}@seb-agents.iam.gserviceaccount.com`;
      const registered = page.waitForResponse((r) => r.url().endsWith(`${ACCESS}/${entryId}/principals`) && r.request().method() === 'POST' && r.status() === 201);
      await identities.getByRole('button', { name: 'Register an identity' }).click();
      const form = page.getByRole('dialog', { name: `Register an identity for ${entryName}` });
      await form.getByLabel('Name').fill('Supplier review runner');
      await expect(form.getByLabel('Issued by')).toHaveValue('google');
      await form.getByLabel('Service account email').fill(serviceAccount);
      await form.getByLabel(/^library read/).check();
      await form.getByRole('button', { name: 'Register' }).click();
      const principalId = ((await (await registered).json()) as { id: string }).id;
      await expect(form).toBeHidden();
      await expect(identities.getByText('Supplier review runner is registered. Its next call gets in.')).toBeVisible();

      const row = identities.locator(`[data-principal-id="${principalId}"]`);
      await expect(row).toContainText(serviceAccount);
      await expect(row.locator('[data-pill]')).toHaveText(['Never used', 'Google', 'library read']);

      const revoked = page.waitForResponse((r) => r.url().endsWith(`${ACCESS}/${entryId}/principals/${principalId}/revoke`) && r.request().method() === 'POST' && r.ok());
      await row.getByRole('button', { name: 'Revoke' }).click();
      const confirm = page.getByRole('dialog', { name: 'Revoke Supplier review runner?' });
      await expect(confirm).toContainText('Revoking asks you to sign in again.');
      await confirm.getByRole('button', { name: 'Revoke identity' }).click();
      await revoked;
      await expect(confirm).toBeHidden();
      await expect(row.locator('[data-pill]').first()).toHaveText('Revoked');
      await expect(row.getByRole('button', { name: 'Revoke' })).toHaveCount(0);
    } finally {
      // Leave no live agent behind, on failure too: the entry is revoked through the route the
      // screen uses, under the sign-in made fresh above. An entry is kept once revoked.
      const stopped = await page.request.post(`${ACCESS}/${entryId}/revoke`, { data: {} });
      expect(stopped.ok()).toBe(true);
    }
  });
  test('ID-S54: an administrator who manages agents is told in words that the library team registers and revokes its own agents\' identities', async ({ page, apiGuard }) => {
    // SPEC 4.2: registering or revoking the identity of a library team agent needs
    // agent_definitions.manage as well as agents.manage. The administrator holds only the
    // second, signs in again when asked, and is refused; the screen says why without naming
    // a permission, and nothing changes. The seeded identity stays live.
    apiGuard.allow(new RegExp(`${PRINCIPALS}(/[^/]+/revoke)?$`), 403, 'the sign-in is not recent, then an agent of the library team needs agent_definitions.manage');
    await signInAs(page, LOGINS.admin, '/console/agent-identities');
    const row = page.locator(`[data-principal-id="${seededId('machine_principal', SWEEPER_IDENTITY)}"]`);
    await expect(row).toContainText(SWEEPER_IDENTITY);
    await expect(row.locator('[data-pill]').first()).toHaveText('Never used');

    // Registering an identity for the sweeper.
    // The first answer asks for a fresh sign-in; the one after it is the refusal.
    const refusedRegister = page.waitForResponse(async (r) => r.url().endsWith(PRINCIPALS) && r.request().method() === 'POST' && ((await r.json()) as { code: string }).code === 'permission_denied');
    await page.getByRole('button', { name: 'Register an identity' }).click();
    const form = page.getByRole('dialog', { name: 'Register an agent identity' });
    await form.getByLabel('Name', { exact: true }).fill(`Second sweeper ${Date.now()}`);
    await form.getByLabel('Issued by').selectOption({ label: 'Entra ID' });
    await form.getByLabel('Application (client) ID').fill(crypto.randomUUID());
    const agent = form.getByLabel('Agent', { exact: true });
    const option = agent.locator('option').filter({ hasText: /^watch-sweeper v\d+$/ });
    await agent.selectOption((await option.getAttribute('value')) ?? '');
    await form.locator('[id="principal-scope-library:read"]').check();
    await form.getByRole('button', { name: 'Register', exact: true }).click();
    await stepUpIfAsked(page, LOGINS.admin, form.getByText(LIBRARY_TEAM_AGENT));
    expect(((await (await refusedRegister).json()) as { requiredPermission: string }).requiredPermission).toBe('agent_definitions.manage');
    await expect(form).not.toContainText('agent_definitions');
    await form.getByRole('button', { name: 'Cancel' }).click();
    await expect(form).toBeHidden();

    // Revoking the sweeper's identity, with the sign-in still fresh.
    await row.getByRole('button', { name: 'Revoke' }).click();
    const confirm = page.getByRole('dialog', { name: `Revoke ${SWEEPER_IDENTITY}?` });
    const refusedRevoke = page.waitForResponse((r) => r.url().endsWith('/revoke') && r.request().method() === 'POST');
    await confirm.getByRole('button', { name: 'Revoke identity' }).click();
    const refusal = (await (await refusedRevoke).json()) as { code: string; requiredPermission: string };
    expect(refusal).toMatchObject({ code: 'permission_denied', requiredPermission: 'agent_definitions.manage' });
    await expect(confirm.getByText(LIBRARY_TEAM_AGENT)).toBeVisible();
    await expect(confirm).not.toContainText('agent_definitions');
    await confirm.getByRole('button', { name: 'Keep it' }).click();

    // Nothing changed: the identity is still live and still never used.
    await page.reload();
    await expect(row.locator('[data-pill]').first()).toHaveText('Never used');
    await expect(row.getByRole('button', { name: 'Revoke' })).toBeVisible();
  });
});
