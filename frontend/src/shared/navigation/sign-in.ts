// Sign-in and step-up go through Entra ID (SEB edition, backend-dotnet/PORTING.md). The API is
// its own backend for frontend: GET /api/v1/auth/sign-in starts the Entra ID
// sign-in and sets the HttpOnly session cookie, so no token ever reaches this
// page. Both routes take `returnTo`, a path in the app, and the API refuses
// anything else (EntraAuth.LocalPath); the same check here keeps a crafted
// address from being carried that far.

/** The sign-in screen: one action, which leaves for Entra ID. */
export const SIGN_IN = '/sign-in';

/** Where the step-up popup lands; it tells its opener and closes. */
export const STEP_UP_DONE = '/step-up-done';

const API_SIGN_IN = '/api/v1/auth/sign-in';

/** A path inside the app, or `/`: never another origin (`//host`), never a backslash a browser reads as a slash. */
export function localPath(value: string | null | undefined): string {
  return typeof value === 'string' && value.startsWith('/') && !value.startsWith('//') && !value.includes('\\') ? value : '/';
}

/** The sign-in screen, remembering where the person was. */
export function signInScreenHref(returnTo: string): string {
  const path = localPath(returnTo);
  return path === '/' ? SIGN_IN : `${SIGN_IN}?returnTo=${encodeURIComponent(path)}`;
}

/** The API's sign-in: a full-page navigation to Entra ID and back to `returnTo`. */
export function entraSignInHref(returnTo: string | null | undefined): string {
  return `${API_SIGN_IN}?returnTo=${encodeURIComponent(localPath(returnTo))}`;
}

let leaving = false;
let signingInAgain = false;

/**
 * While the person is asked to sign in again on the page they are on, because a
 * write found the session ended (StepUpProvider.tsx), nothing sends them away:
 * what they typed stays on the page.
 */
export function setSigningInAgain(value: boolean): void {
  signingInAgain = value;
}

export function isSigningInAgain(): boolean {
  return signingInAgain;
}

/**
 * Sends the person to the sign-in screen with the page they were on, once: a
 * screen that fires several reads at once gets several 401s. Only the path
 * travels, never the query, which can carry a search or a record's content.
 * The sign-in screen and the step-up popup never send themselves there, and a
 * page whose person is being asked to sign in again stays where it is.
 */
export function goToSignIn(): void {
  const { pathname } = window.location;
  if (leaving || signingInAgain || pathname === SIGN_IN || pathname === STEP_UP_DONE) return;
  leaving = true;
  window.location.assign(signInScreenHref(pathname));
}

/** Tests reset the module-level state between cases. */
export function resetSignInForTests(): void {
  leaving = false;
  signingInAgain = false;
}
