import type { Page } from '@playwright/test';

import { expect, type ApiGuard } from './api-guard';

// Entra ID for the SEB journeys (tag @seb). The stack these run on is the .NET
// API with its E2E seed and a mock OpenID Connect server standing in for
// Entra ID: navikt/mock-oauth2-server with `interactiveLogin` on, whose login
// page is a form with a free `username` field, a `claims` field that takes
// JSON, and a "Sign-in" button (its README, fetched 2026-12-15). The API's
// authority points at that server's issuer for the run. The journeys sign in
// through the app's own sign-in screen and that page, as a person would; no
// token or cookie is ever set by hand.
//
// The person's claims are the ones the API reads (UserDirectory.cs): `tid`
// must be the configured tenant, `oid` is the stable id, `roles` are the
// Entra app roles that become roles here ("ComplianceWatch.<key>",
// db/migrations/0003_seb_edition.sql). A step-up also carries `acrs` with the
// configured authentication context and a fresh `auth_time`.

/** The tenant the API trusts (ENTRA_TENANT_ID on the SEB E2E stack). */
export const ENTRA_TENANT_ID = process.env.E2E_ENTRA_TENANT_ID ?? '7c9e6679-7425-40de-944b-e07fc1f90ae7';
/** The authentication context a step-up must carry (STEP_UP_AUTH_CONTEXT on the stack). */
export const STEP_UP_AUTH_CONTEXT = process.env.E2E_STEP_UP_AUTH_CONTEXT ?? 'c1';

export interface EntraPerson {
  oid: string;
  name: string;
  email: string;
  /** Entra app roles. */
  roles: readonly string[];
}

/** The people of the SEB journeys. Each becomes a member on first sign-in with the roles named here. */
export const SEB_PEOPLE = {
  admin: { oid: '0b1c7a52-5d0e-4f43-9a0e-1f6a3c2b9d01', name: 'Sara Lindqvist', email: 'sara.lindqvist@seb.test', roles: ['ComplianceWatch.admin'] },
  officer: { oid: '0b1c7a52-5d0e-4f43-9a0e-1f6a3c2b9d02', name: 'Erik Johansson', email: 'erik.johansson@seb.test', roles: ['ComplianceWatch.compliance_officer'] },
  reader: { oid: '0b1c7a52-5d0e-4f43-9a0e-1f6a3c2b9d03', name: 'Oskar Lund', email: 'oskar.lund@seb.test', roles: ['ComplianceWatch.reader'] },
  /** Signed in to Entra ID but given no app role for this service: refused. */
  noRole: { oid: '0b1c7a52-5d0e-4f43-9a0e-1f6a3c2b9d04', name: 'Maja Berg', email: 'maja.berg@seb.test', roles: [] },
} as const satisfies Record<string, EntraPerson>;

function claimsOf(person: EntraPerson, stepUp: boolean): string {
  const base = { tid: ENTRA_TENANT_ID, oid: person.oid, name: person.name, email: person.email, preferred_username: person.email, roles: person.roles };
  return JSON.stringify(stepUp ? { ...base, acrs: [STEP_UP_AUTH_CONTEXT], auth_time: Math.floor(Date.now() / 1000) } : base);
}

/** Fills the mock Entra ID login page the browser is on and submits it. */
export async function answerEntra(page: Page, person: EntraPerson, stepUp = false): Promise<void> {
  const subject = page.locator('input[name="username"]');
  await expect(subject).toBeVisible();
  await subject.fill(person.oid);
  await page.locator('textarea[name="claims"]').fill(claimsOf(person, stepUp));
  await page.getByRole('button', { name: 'Sign-in' }).click();
}

/** Signs in through the app's sign-in screen and Entra ID, landing on `path` (default Today). */
export async function signInWithEntra(page: Page, person: EntraPerson, path = '/'): Promise<void> {
  await page.goto(path);
  await expect(page).toHaveURL(/\/sign-in(\?|$)/);
  await page.getByRole('link', { name: 'Sign in with Entra ID' }).click();
  await answerEntra(page, person);
  await expect(page).toHaveURL((url) => url.pathname === path);
  await expect(page.locator('[data-who-panel]')).toContainText(person.name);
}

/** Opens the account menu in the rail and chooses an item. */
export async function chooseFromAccountMenu(page: Page, item: string): Promise<void> {
  await page.locator('[data-who-panel]').getByRole('button', { name: /account menu$/ }).click();
  await page.getByRole('menuitem', { name: item, exact: true }).click();
}

/** Signs out from the account menu and lands on the sign-in screen. */
export async function signOutOfEntra(page: Page): Promise<void> {
  await chooseFromAccountMenu(page, 'Sign out');
  await expect(page).toHaveURL(/\/sign-in$/);
}

/** A browser with no session yet asks for the signed-in person once and is told there is none. */
export function allowNoSession(apiGuard: ApiGuard): void {
  apiGuard.allow(/\/api\/v1\/me$/, 401, 'no session yet on a fresh browser context');
}
