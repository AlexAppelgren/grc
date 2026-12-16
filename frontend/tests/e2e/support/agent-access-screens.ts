import type { Page } from '@playwright/test';

import { expect, type ApiGuard } from './api-guard';
import { allowStepUp, type Person, stepUpIfAsked } from './sign-in';

// An agent the organisation runs itself, set up the way its administrator does it (ACC-01,
// ACC-03 as the SEB edition amends them): registered under Admin, Agents, Access, then
// given the workload identity it already has, a Google service account or an Entra ID
// application, on its entry page. Each write asks for a fresh Entra ID sign-in. Nothing
// secret is made, shown or stored, so there is nothing here to keep out of a report.
//
// Every helper takes the person signed in on the page, because a step-up is that same
// person signing in again.

const ACCESS = '/admin/agents/access';
const API = '/api/v1/agent-access';

/** The first answer of an entry or identity write: 403 `step_up_required`, which opens the prompt. */
export function allowAgentAccessStepUps(apiGuard: ApiGuard): void {
  allowStepUp(apiGuard, /\/api\/v1\/agent-access(\/[^/]+(\/(tenant-reach|revoke|principals(\/[^/]+\/revoke)?))?)?$/);
}

/** Registers an entry over the whole regulatory scope, owned by the first team offered, and returns its id. */
export async function registerEntry(page: Page, person: Person, name: string): Promise<string> {
  await page.goto(ACCESS);
  await page.getByRole('button', { name: 'Register an agent' }).click();
  const dialog = page.getByRole('dialog', { name: 'Register an agent' });
  await dialog.getByLabel('Name', { exact: true }).fill(name);
  await dialog.getByLabel('Purpose', { exact: true }).fill('Builds the order router and asks what applies to it.');
  const team = dialog.getByLabel('Owned by', { exact: true });
  await expect(team.locator('option')).not.toHaveCount(1);
  await team.selectOption({ index: 1 });
  const created = page.waitForResponse((r) => new URL(r.url()).pathname === API && r.request().method() === 'POST' && r.status() === 201);
  await dialog.getByRole('button', { name: 'Register', exact: true }).click();
  await stepUpIfAsked(page, person, page.getByText('Registered. Register the identity it runs as so it can read.'));
  return ((await (await created).json()) as { id: string }).id;
}

export async function openEntry(page: Page, entryId: string): Promise<void> {
  await page.goto(`${ACCESS}/${entryId}`);
  await expect(page.locator(`[data-entry="${entryId}"]`)).toBeVisible();
}

/** Switches the entry's own half of register reach on; the organisation's half must already be on. */
export async function allowEntryReach(page: Page, person: Person, entryId: string): Promise<void> {
  await openEntry(page, entryId);
  const toggle = page.locator('[data-entry-reach]').getByLabel('Reads our register decisions');
  await expect(toggle).toBeEnabled();
  // The box follows the server's answer, so it is clicked rather than checked.
  await toggle.click();
  await stepUpIfAsked(page, person, page.locator('[data-entry-reach] input[type="checkbox"]:checked'));
}

export interface IdentityRequest {
  name: string;
  issuer: 'google' | 'entra';
  /** A service account's email for Google, an application (client) id for Entra ID. */
  subject: string;
  scopes: readonly string[];
}

/** Registers the identity the entry's agent runs as, on the entry's page, and returns the identity's id. */
export async function registerEntryIdentity(page: Page, person: Person, entryId: string, request: IdentityRequest): Promise<string> {
  await openEntry(page, entryId);
  const identities = page.locator('[data-identities]');
  await identities.getByRole('button', { name: 'Register an identity' }).click();
  const form = page.getByRole('dialog', { name: /^Register an identity for / });
  await form.getByLabel('Name', { exact: true }).fill(request.name);
  await form.getByLabel('Issued by').selectOption(request.issuer);
  await form.getByLabel(request.issuer === 'google' ? 'Service account email' : 'Application (client) ID').fill(request.subject);
  // A scope's label reads its key as words, then what it reads.
  for (const scope of request.scopes) await form.getByLabel(new RegExp(`^${scope.replace(/[._:-]/g, ' ')}`)).check();
  const registered = page.waitForResponse((r) => new URL(r.url()).pathname === `${API}/${entryId}/principals` && r.request().method() === 'POST' && r.status() === 201);
  await form.getByRole('button', { name: 'Register', exact: true }).click();
  await stepUpIfAsked(page, person, identities.getByText(`${request.name} is registered. Its next call gets in.`));
  return ((await (await registered).json()) as { id: string }).id;
}

/** Revokes the entry, which stops every identity under it; a revoked one is left alone. */
export async function revokeEntry(page: Page, person: Person, entryId: string): Promise<void> {
  await openEntry(page, entryId);
  if ((await page.locator('[data-entry-revoked]').count()) > 0) return;
  await page.getByRole('button', { name: 'Revoke', exact: true }).first().click();
  await page.getByRole('dialog').getByRole('button', { name: 'Revoke the agent' }).click();
  await stepUpIfAsked(page, person, page.locator('[data-entry-revoked]'));
}
