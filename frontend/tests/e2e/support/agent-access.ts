import type { Page, Response } from '@playwright/test';

import { type ApiGuard, expect } from './api-guard';
import { type Person, stepUpIfAsked } from './sign-in';

// Agent access as an administrator works it (ACC-01, ACC-03 as amended, ACC-08, J-11), through
// /admin/agents/access and /admin/security, each write behind a fresh Entra ID sign-in. The
// agent itself is an Entra ID application registered on its entry (docs/seb/SPEC.md 4.2):
// support/machine.ts gives it its own token, and nothing secret is made or shown here.

const ACCESS_ROUTES = /\/api\/v1\/agent-access(\/[^?]*)?$/;
const REACH_ROUTES = /\/api\/v1\/tenant\/reach\/(requests|off)(\/[^?]*)?$/;

/** The first answer of every agent access and reach write: 403 step_up_required, which opens the prompt. */
export function allowAccessStepUps(apiGuard: ApiGuard): void {
  apiGuard.allow(ACCESS_ROUTES, 403, 'an agent access write is not recent enough and asks for a fresh Entra ID sign-in first');
  apiGuard.allow(REACH_ROUTES, 403, 'a reach write is not recent enough and asks for a fresh Entra ID sign-in first');
}

const writeTo = (suffix: RegExp, method: string) => (r: Response) => suffix.test(new URL(r.url()).pathname) && r.request().method() === method && r.ok();

export interface EntryRequest {
  /** Unique to the attempt, so a retry never finds an earlier attempt's entry. */
  name: string;
  purpose: string;
  /** The owning team's key, such as `trading`. */
  team: string;
  /** Department names to narrow it to; none reads the whole regulatory scope. */
  departments: readonly string[];
}

/** Registers an entry on /admin/agents/access as `person` and returns its id. */
export async function registerEntry(page: Page, person: Person, request: EntryRequest): Promise<string> {
  await page.goto('/admin/agents/access');
  await page.getByRole('button', { name: 'Register an agent' }).click();
  const form = page.locator('[data-entry-form]');
  await form.getByLabel('Name', { exact: true }).fill(request.name);
  await form.getByLabel('Purpose', { exact: true }).fill(request.purpose);
  await form.getByLabel('Owned by', { exact: true }).selectOption(request.team);
  for (const department of request.departments) {
    await form.getByRole('checkbox', { name: new RegExp(`^${department}`) }).check();
  }
  const created = page.waitForResponse(writeTo(/\/api\/v1\/agent-access$/, 'POST'));
  await form.getByRole('button', { name: 'Register', exact: true }).click();
  await stepUpIfAsked(page, person, page.getByText('Registered. Register the identity it runs as so it can read.', { exact: true }));
  return ((await (await created).json()) as { id: string }).id;
}

/**
 * Registers the Entra ID application `applicationId` as the identity the entry's agent reads
 * with, holding `scopes`, on the entry's page as `person`.
 */
export async function registerEntryIdentity(page: Page, person: Person, entryId: string, applicationId: string, scopes: readonly string[]): Promise<void> {
  await page.goto(`/admin/agents/access/${entryId}`);
  const identities = page.locator('[data-identities]');
  await identities.getByRole('button', { name: 'Register an identity' }).click();
  const form = page.locator('[data-principal-form]');
  const name = `Build server ${applicationId.slice(-8)}`;
  await form.getByLabel('Name', { exact: true }).fill(name);
  await form.getByLabel('Issued by').selectOption({ label: 'Entra ID' });
  await form.getByLabel('Application (client) ID').fill(applicationId);
  for (const scope of scopes) await form.locator(`[id="principal-scope-${scope}"]`).check();
  await form.getByRole('button', { name: 'Register', exact: true }).click();
  await stepUpIfAsked(page, person, identities.getByText(`${name} is registered. Its next call gets in.`));
}

/** Switches the entry's own half of reach on, on its page, as `person`. */
export async function enableEntryReach(page: Page, person: Person, entryId: string): Promise<void> {
  await page.goto(`/admin/agents/access/${entryId}`);
  const toggle = page.locator('[data-entry-reach]').getByRole('checkbox', { name: /^Reads our register decisions/ });
  await expect(toggle).toBeEnabled();
  // The box follows the server's answer, so it is clicked rather than checked.
  await toggle.click();
  await stepUpIfAsked(page, person, page.locator('[data-entry-reach] input[type="checkbox"]:checked'));
}

/** Revokes the entry on its page as `person`, if it is still active; safe from a teardown. */
export async function revokeEntry(page: Page, person: Person, entryId: string): Promise<void> {
  await page.goto(`/admin/agents/access/${entryId}`);
  // The entry's own Revoke heads the page; each live identity has one of its own further down.
  const revoke = page.getByRole('button', { name: 'Revoke', exact: true }).first();
  await expect(revoke.or(page.locator('[data-entry-revoked]')).first()).toBeVisible();
  if (!(await revoke.isVisible())) return;
  await revoke.click();
  await page.getByRole('dialog').getByRole('button', { name: 'Revoke the agent' }).click();
  await stepUpIfAsked(page, person, page.getByText('Revoked. Its identities stopped working.', { exact: true }));
}

/** The organisation's half of reach: `requester` asks on Security, `approver`, another holder of security.manage, approves. */
export async function switchTenantReachOn(requester: Page, requesterPerson: Person, approver: Page, approverPerson: Person): Promise<void> {
  await requester.goto('/admin/security');
  const panel = requester.locator('[data-tenant-reach]');
  await expect(panel).toHaveAttribute('data-tenant-reach', /^(on|off|pending)$/);
  if ((await panel.getAttribute('data-tenant-reach')) === 'off') {
    await panel.getByRole('button', { name: 'Ask to switch it on' }).click();
    await stepUpIfAsked(requester, requesterPerson, requester.locator('[data-tenant-reach="pending"]'));
  }
  await approver.goto('/admin/security');
  const other = approver.locator('[data-tenant-reach]');
  await expect(other).toHaveAttribute('data-tenant-reach', /^(on|pending)$/);
  if ((await other.getAttribute('data-tenant-reach')) === 'pending') {
    await other.getByRole('button', { name: 'Approve and confirm' }).click();
    await stepUpIfAsked(approver, approverPerson, approver.locator('[data-tenant-reach="on"]'));
  }
  await expect(other).toHaveAttribute('data-tenant-reach', 'on');
}

/** Switches the organisation's reach off on Security as `person` if it is on; safe from a teardown. */
export async function switchTenantReachOff(page: Page, person: Person): Promise<void> {
  await page.goto('/admin/security');
  const panel = page.locator('[data-tenant-reach]');
  await expect(panel).toHaveAttribute('data-tenant-reach', /^(on|off|pending)$/);
  if ((await panel.getAttribute('data-tenant-reach')) !== 'on') return;
  await panel.getByRole('button', { name: 'Switch off' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Switch off' }).click();
  await stepUpIfAsked(page, person, page.locator('[data-tenant-reach="off"]'));
}
