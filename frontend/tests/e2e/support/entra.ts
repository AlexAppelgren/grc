import type { Page } from '@playwright/test';

import { expect } from './api-guard';
import { ENTRA_TENANT_ID, STEP_UP_AUTH_CONTEXT } from './entra-tenant';

// Entra ID for the journeys. The stack they run on is the .NET API with its E2E seed and a
// mock OpenID Connect server standing in for Entra ID: navikt/mock-oauth2-server with
// `interactiveLogin` on, whose login page is a form with a free `username` field, a `claims`
// field that takes JSON, and a "Sign-in" button (its README, fetched 2026-12-15). The API's
// authority points at that server's issuer for the run. This module is that page and nothing
// else; the journeys sign in, step up and sign out through support/sign-in.ts, which sends
// them here through the app's own sign-in screen, as a person would. No token or cookie is
// ever set by hand.
//
// The person's claims are the ones the API reads (UserDirectory.cs): `tid` must be the
// configured tenant (the mock server writes its issuer path, which start-backend-seb.sh makes
// the tenant id, over the one typed here), `oid` is the stable id, `roles` are the Entra app
// roles that become roles here ("ComplianceWatch.<key>", db/migrations/0003_seb_edition.sql).
// A step-up also carries `acrs` with the configured authentication context and a fresh
// `auth_time`.

export { ENTRA_TENANT_ID, STEP_UP_AUTH_CONTEXT };

export interface EntraPerson {
  oid: string;
  name: string;
  email: string;
  /** Entra app roles. */
  roles: readonly string[];
}

function claimsOf(person: EntraPerson, stepUp: boolean): string {
  const base = { tid: ENTRA_TENANT_ID, oid: person.oid, name: person.name, email: person.email, preferred_username: person.email, roles: person.roles };
  return JSON.stringify(stepUp ? { ...base, acrs: [STEP_UP_AUTH_CONTEXT], auth_time: Math.floor(Date.now() / 1000) } : base);
}

/**
 * Fills the mock Entra ID login page the browser is on and submits it. With `stepUp`, the
 * token also carries the authentication context and a fresh sign-in time, as Entra ID's does
 * after the person proved themselves again.
 */
export async function answerEntra(page: Page, person: EntraPerson, stepUp = false): Promise<void> {
  const subject = page.locator('input[name="username"]');
  await expect(subject).toBeVisible();
  await page.locator('textarea[name="claims"]').fill(claimsOf(person, stepUp));
  await subject.fill(person.oid);
  // Enter submits the form. The provider's page is not laid out for a narrow phone: at 320 px
  // its "Sign-in" button never settles under a tap, and how that page looks is not ours to test.
  await subject.press('Enter');
}
