import { createHash } from 'node:crypto';

import type { APIResponse, Locator, Page } from '@playwright/test';

import { expect } from './api-guard';
import { type Person, stepUpIfAsked } from './sign-in';

// The console's agent screens as the library team works them (AGT-S4, AGT-S10, AGT-S13): an
// agent definition and its versions, the identities the library team's agents call with, and
// the direct requests a journey sends as the person signed in.
//
// A direct request goes to the web app's own origin, as the app's requests do, and so carries
// the session the person signed in with and nothing set by hand. It is how a journey proves
// the server's own answer to a request the screen never offers to send.

/**
 * The fixed id the seed gives a row (backend-dotnet, Seed/SeedSql.cs `Id`): the same key
 * gives the same id on every run, so a journey can name a seeded row without reading it first.
 */
export function seededId(kind: string, key: string): string {
  const hash = createHash('sha256').update(`compliance-watch-e2e:${kind}:${key}`).digest().subarray(0, 16);
  hash[6] = ((hash[6] ?? 0) & 0x0f) | 0x80;
  hash[8] = ((hash[8] ?? 0) & 0x3f) | 0x80;
  const hex = hash.toString('hex');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

/** The sweeper's seeded runs (Seed/E2ESeed.Agents.cs): one under version 1, one under version 2. */
export const SWEEPER_RUN_ON_V1 = seededId('agent_run', 'sweeper-on-v1');
export const SWEEPER_RUN_ON_V2 = seededId('agent_run', 'sweeper-on-v2');

/** One request to the API as the person `page` is signed in as. */
export interface SessionApi {
  get(path: string): Promise<APIResponse>;
  post(path: string, data: unknown): Promise<APIResponse>;
  put(path: string, data: unknown): Promise<APIResponse>;
}

export function sessionApi(page: Page): SessionApi {
  return {
    get: (path) => page.request.get(`/api/v1${path}`),
    post: (path, data) => page.request.post(`/api/v1${path}`, { data }),
    put: (path, data) => page.request.put(`/api/v1${path}`, { data }),
  };
}

/** The answer's body once its status is the one expected; the problem's own words otherwise. */
export async function answered<T = unknown>(call: Promise<APIResponse>, status: number): Promise<T> {
  const response = await call;
  expect(response.status(), `${response.url()} answered ${await response.text()}`).toBe(status);
  return (await response.json()) as T;
}

/** A version row on the definition screen. */
export function versionRow(page: Page, versionNo: number): Locator {
  return page.locator(`[data-agent-versions] [data-agent-version="${versionNo}"]`);
}

/** The "Current" pill of a version row, the version new runs start on. */
export function currentPill(row: Locator): Locator {
  return row.locator('[data-pill]', { hasText: /^Current$/ });
}

/**
 * Opens one agent definition in the console and reads its versions as the screen
 * does. Returns the numbers published, newest first.
 */
export async function openDefinition(page: Page, agentKey: string): Promise<number[]> {
  const read = page.waitForResponse((r) => new URL(r.url()).pathname === `/api/v1/agent-definitions/${agentKey}` && r.ok());
  await page.goto(`/console/agents/${agentKey}`);
  const { versions } = (await (await read).json()) as { versions: { versionNo: number }[] };
  await expect(page.locator('[data-agent-versions] [data-agent-version]')).toHaveCount(versions.length);
  return versions.map((v) => v.versionNo);
}

/** Publishes `versionNo` from the screen's form as `person`, with a fresh Entra ID sign-in when asked. */
export async function publishVersion(page: Page, person: Person, versionNo: number, changeNote: string): Promise<void> {
  await page.getByRole('button', { name: 'Publish a version' }).click();
  const form = page.getByRole('dialog', { name: 'Publish a new version' });
  await form.getByLabel('Version', { exact: true }).fill(String(versionNo));
  await form.getByLabel('What changed', { exact: true }).fill(changeNote);
  await form.getByRole('button', { name: `Publish version ${versionNo}` }).click();
  await stepUpIfAsked(page, person, versionRow(page, versionNo));
}

export interface AgentIdentity {
  /** The person's own name for it, unique to the attempt. */
  name: string;
  /** The agent definition's key, such as `watch-sweeper`. */
  agent: string;
  /** The Entra ID application (client) id the agent's tokens carry. */
  applicationId: string;
  scopes: readonly string[];
}

/**
 * Registers the Entra ID application one of the library team's agents calls with, on
 * /console/agent-identities as `person`, and returns the identity's id. The journey declares
 * the first 403 with allowStepUp().
 */
export async function registerAgentIdentity(page: Page, person: Person, identity: AgentIdentity): Promise<string> {
  await page.goto('/console/agent-identities');
  await page.getByRole('button', { name: 'Register an identity' }).click();
  const form = page.getByRole('dialog', { name: 'Register an agent identity' });
  await form.getByLabel('Name', { exact: true }).fill(identity.name);
  await form.getByLabel('Issued by').selectOption({ label: 'Entra ID' });
  await form.getByLabel('Application (client) ID').fill(identity.applicationId);
  // The option names the agent and its current version, which another journey may publish past.
  const agent = form.getByLabel('Agent', { exact: true });
  const option = agent.locator('option').filter({ hasText: new RegExp(`^${identity.agent} v\\d+$`) });
  await expect(option).toHaveCount(1);
  await agent.selectOption((await option.getAttribute('value')) ?? '');
  for (const scope of identity.scopes) await form.locator(`[id="principal-scope-${scope}"]`).check();
  const registered = page.waitForResponse((r) => new URL(r.url()).pathname === '/api/v1/agent-principals' && r.request().method() === 'POST' && r.status() === 201);
  await form.getByRole('button', { name: 'Register', exact: true }).click();
  await stepUpIfAsked(page, person, page.getByText(`${identity.name} is registered. Its next call gets in.`));
  return ((await (await registered).json()) as { id: string }).id;
}

/** Revokes an agent identity on /console/agent-identities if it is still live; safe from a teardown. */
export async function revokeAgentIdentity(page: Page, person: Person, identityId: string, name: string): Promise<void> {
  await page.goto('/console/agent-identities');
  const row = page.locator(`[data-principal-id="${identityId}"]`);
  await expect(row).toBeVisible();
  const revoke = row.getByRole('button', { name: 'Revoke' });
  if (!(await revoke.isVisible())) return;
  await revoke.click();
  await page.getByRole('dialog', { name: `Revoke ${name}?` }).getByRole('button', { name: 'Revoke identity' }).click();
  await stepUpIfAsked(page, person, row.locator('[data-pill]', { hasText: /^Revoked$/ }));
}
