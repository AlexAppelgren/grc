import type { APIRequestContext, Locator, Page } from '@playwright/test';

import roster from '../../../../backend-dotnet/src/ComplianceWatch.Api/Seed/e2e-logins.json' with { type: 'json' };

import { expect, type ApiGuard } from './api-guard';
import { answerEntra, type EntraPerson } from './entra';

// The one sign-in layer of the journeys (CLAUDE.md section 11, SEB edition): the people,
// signing in, stepping up and signing out, all through the app's own screens and the
// identity provider's page (support/entra.ts). No token or cookie is ever set by hand.
//
// The people are the E2E roster, the same file seed-e2e reads
// (backend-dotnet/src/ComplianceWatch.Api/Seed/e2e-logins.json), so a person signs in
// under the Entra object id their seeded work is waiting for. To add a person, add them to
// that file; README.md in this folder says who is reserved for which journey.

export interface Person extends EntraPerson {
  /** What the organisation calls them: the title on their membership. */
  title: string;
  /** The language the app shows them. */
  locale: string;
}

type RosterEntry = (typeof roster.logins)[keyof typeof roster.logins];

function personOf(entry: RosterEntry): Person {
  return {
    oid: entry.oid,
    name: entry.name,
    email: entry.email,
    // Entra app roles: the system roles and the library team's (db/migrations/0003_seb_edition.sql).
    roles: [...entry.roles, ...entry.platformRoles].map((role) => `ComplianceWatch.${role}`),
    title: entry.title,
    locale: entry.locale,
  };
}

/**
 * The people the journeys sign in as: one per system role, the library team (two editors and
 * the platform administrator), the people the seeded work names, a person an administrator
 * deactivated and a person with no role here.
 */
export const LOGINS = Object.fromEntries(Object.entries(roster.logins).map(([key, entry]) => [key, personOf(entry)])) as Readonly<
  Record<keyof typeof roster.logins, Person>
>;

/** The API itself, for the few reads a journey makes outside the page (a calendar client, the mail outbox). */
export const BACKEND_URL = process.env.E2E_BACKEND_URL ?? `http://localhost:${process.env.E2E_BACKEND_PORT ?? '8000'}`;

/**
 * A login of the other edition that this one does not have: a second bank, an invitation, a
 * passkey, a personal token. It keeps a journey that is not ported yet compiling, and stops
 * it at the step that needs rewriting. README.md says how to port it; when the last caller is
 * ported, this goes.
 */
export function notInThisEdition(login: string): never {
  throw new Error(`sign-in: the login "${login}" does not exist in the SEB edition (one organisation, Entra ID). Port this journey: frontend/tests/e2e/README.md.`);
}

/**
 * A journey that opens a gated screen with no session is asked for the signed-in person once
 * and told there is none. `signInAs` starts on the sign-in screen and never needs this.
 */
export function allowFreshContext(apiGuard: ApiGuard): void {
  apiGuard.allow(/\/api\/v1\/me$/, 401, 'no session yet on a fresh browser context');
}

/** The shell's navigation landmark, in the language the person reads. */
function mainNavigation(page: Page, person: Person): Locator {
  return page.getByRole('navigation', { name: person.locale === 'sv' ? 'Huvudmeny' : 'Main' }).first();
}

/**
 * Signs in through the app's sign-in screen and Entra ID, landing on `path` (default Today).
 * The shell renders only for a signed-in person, and exactly one main navigation is visible at
 * every width: the rail from 1024 px, the tab bar below it.
 */
export async function signInAs(page: Page, person: Person, path = '/'): Promise<void> {
  await page.goto(path === '/' ? '/sign-in' : `/sign-in?returnTo=${encodeURIComponent(path)}`);
  await page.getByRole('link', { name: 'Sign in with Entra ID' }).click();
  await answerEntra(page, person);
  await expect(page).toHaveURL((url) => `${url.pathname}${url.search}` === path, { timeout: 15_000 });
  await expect(mainNavigation(page, person)).toBeVisible({ timeout: 15_000 });
}

/** Declares the first answer of a guarded action: 403 `step_up_required`, which opens the prompt. */
export function allowStepUp(apiGuard: ApiGuard, route: RegExp): void {
  apiGuard.allow(route, 403, 'the sign-in is not recent, so the API asks for a step-up');
}

/**
 * Answers the step-up prompt a guarded action opened: the person signs in again with Entra ID
 * in the window the prompt opens, under the authentication context a step-up needs. The window
 * reports back and closes itself, and the page retries the action once.
 */
export async function stepUp(page: Page, person: Person): Promise<void> {
  const prompt = page.getByRole('dialog', { name: 'Confirm it is you' });
  await expect(prompt).toBeVisible();
  const opened = page.waitForEvent('popup');
  await prompt.getByRole('button', { name: 'Sign in with Entra ID' }).click();
  const popup = await opened;
  const closed = popup.waitForEvent('close');
  await answerEntra(popup, person, true);
  await closed;
  await expect(prompt).toBeHidden();
}

/**
 * For an action whose step-up may still be fresh from an earlier one in the same session:
 * answers the prompt if it opens, and settles once `done` is on screen either way.
 */
export async function stepUpIfAsked(page: Page, person: Person, done: Locator): Promise<void> {
  const prompt = page.getByRole('dialog', { name: 'Confirm it is you' });
  await expect(prompt.or(done).first()).toBeVisible();
  if (await prompt.isVisible()) await stepUp(page, person);
  await expect(done).toBeVisible();
}

/** Below 1024 px: opens the More sheet from the tab bar and returns it. */
export async function openMore(page: Page): Promise<Locator> {
  await page.getByRole('navigation', { name: 'Main' }).getByRole('button', { name: 'More' }).click();
  const sheet = page.getByRole('dialog', { name: 'More' });
  await expect(sheet).toBeVisible();
  return sheet;
}

/** From 1024 px: opens the account menu in the rail and chooses an item. */
export async function chooseFromAccountMenu(page: Page, item: string): Promise<void> {
  await page.locator('[data-who-panel]').getByRole('button', { name: /, account menu$/ }).click();
  await page.getByRole('menuitem', { name: item, exact: true }).click();
}

/** Signs out, from the More sheet below 1024 px and the rail's account menu from there, and lands on the sign-in screen. */
export async function signOut(page: Page): Promise<void> {
  // Settle first: a screen still loading its data would send its next request after the
  // session had ended, and that request answers 401.
  await expect(page.locator('[data-loading-state]')).toHaveCount(0);
  if ((page.viewportSize()?.width ?? 1280) < 1024) {
    await (await openMore(page)).getByRole('button', { name: 'Sign out' }).click();
  } else {
    await chooseFromAccountMenu(page, 'Sign out');
  }
  await expect(page).toHaveURL(/\/sign-in$/);
  await expect(page.getByRole('link', { name: 'Sign in with Entra ID' })).toBeVisible();
}

/** Admin's tab bar (D-137): a section is offered when its group's tab lists it. */
export function adminSection(page: Page, id: string): Locator {
  return page.locator(`[data-admin-sections~="${id}"]`);
}

/** Opens an admin section from the tab bar: its group's tab, then the section's own tab. */
export async function openAdminSection(page: Page, id: string): Promise<void> {
  await adminSection(page, id).click();
  await page.locator(`[data-admin-section="${id}"]`).click();
}

/** The quiet Restricted screen, distinct from Next's own route announcer (also role=alert). */
export function restrictedScreen(page: Page): Locator {
  return page.getByRole('alert').filter({ hasText: 'This page is not available to you' });
}

export interface OutboxMessage {
  to: string;
  subject: string;
  body: string;
}

/** The stand-in mailer's outbox, a route the API has in E2E mode only (GET /api/v1/e2e/mail-outbox). */
export async function mailOutbox(request: APIRequestContext): Promise<OutboxMessage[]> {
  const response = await request.get(`${BACKEND_URL}/api/v1/e2e/mail-outbox`);
  expect(response.ok(), `mail outbox answered ${response.status()}`).toBe(true);
  const body: unknown = await response.json();
  return Array.isArray(body) ? (body as OutboxMessage[]) : ((body as { items?: OutboxMessage[] }).items ?? []);
}

/** The mail sent to one person, or to one address. */
export function mailsTo(outbox: OutboxMessage[], to: Person | string): OutboxMessage[] {
  const address = (typeof to === 'string' ? to : to.email).toLowerCase();
  return outbox.filter((m) => m.to.toLowerCase() === address);
}
