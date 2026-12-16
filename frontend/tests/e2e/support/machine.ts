import type { APIRequestContext, PlaywrightWorkerArgs } from '@playwright/test';

import { expect } from './api-guard';
import { ENTRA_TENANT_ID } from './entra-tenant';
import { BACKEND_URL } from './sign-in';

// A machine as the journeys run one (docs/seb/SPEC.md 4.2): an agent is an Entra ID
// application a person registered as an identity, on the console for one of the library
// team's agents or on an agent access entry for one the organisation runs itself. It holds no
// key of ours. It asks the identity provider for a token of its own with the client
// credentials grant, as an application does at Entra ID, and calls the API with it; the API
// finds the registered identity by the application id the token carries. The provider here
// is the stand-in support/start-backend-seb.sh starts, which accepts every application, so
// what lets a machine in is the registration alone, and what stops it is the revocation.
//
// This is the machine's own sign-in and never a person's: nothing here touches a browser.

const backend = new URL(BACKEND_URL);
const TOKEN_URL = `http://127.0.0.1:${process.env.E2E_IDP_PORT ?? Number(backend.port) + 1}/${ENTRA_TENANT_ID}/token`;

/**
 * An application (client) id for one attempt. An identity that was revoked is never
 * registered again, so every attempt registers an application of its own.
 */
export function newApplicationId(label: string): string {
  return `${label}-${crypto.randomUUID()}`;
}

/** The API as the application `applicationId` calls it: its own token and nothing else. */
export async function machineAs(playwright: PlaywrightWorkerArgs['playwright'], applicationId: string): Promise<APIRequestContext> {
  const provider = await playwright.request.newContext();
  try {
    const answer = await provider.post(TOKEN_URL, { form: { grant_type: 'client_credentials', client_id: applicationId, client_secret: 'e2e-only-not-a-secret' } });
    expect(answer.ok(), `the identity provider answered ${answer.status()} for ${applicationId}`).toBe(true);
    const { access_token: token } = (await answer.json()) as { access_token: string };
    return await playwright.request.newContext({ baseURL: BACKEND_URL, extraHTTPHeaders: { Authorization: `Bearer ${token}` } });
  } finally {
    await provider.dispose();
  }
}
