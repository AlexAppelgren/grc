// The Entra ID tenant and step-up authentication context of the SEB stack, in a module of
// their own so that playwright.config.ts hands the same values to the API it starts
// (support/start-backend-seb.sh) as support/entra.ts puts in the test people's tokens.

/** The tenant the API trusts (ENTRA_TENANT_ID on the SEB E2E stack). */
export const ENTRA_TENANT_ID = process.env.E2E_ENTRA_TENANT_ID ?? '7c9e6679-7425-40de-944b-e07fc1f90ae7';
/** The authentication context a step-up must carry (STEP_UP_AUTH_CONTEXT on the stack). */
export const STEP_UP_AUTH_CONTEXT = process.env.E2E_STEP_UP_AUTH_CONTEXT ?? 'c1';
