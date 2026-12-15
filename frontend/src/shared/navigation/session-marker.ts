/**
 * Whether a request carries a session, for the app host's front door
 * (shared/navigation/hosts.ts). The API is its own backend for frontend (SEB
 * edition, backend-dotnet/PORTING.md) and sets its HttpOnly session cookie on this host, since the browser
 * reaches the API through it (next.config.ts), so the web server sees the
 * cookie itself. Its name has the `__Host-` prefix when the app is served over
 * HTTPS and none on a local http address (SessionCookie in the API). Presence
 * is a hint, never a proof: a stale cookie shows the gate, which asks the API.
 */
export const SESSION_COOKIES = ['__Host-cw-session', 'cw-session'] as const;

export function holdsSession(cookies: { has(name: string): boolean }): boolean {
  return SESSION_COOKIES.some((name) => cookies.has(name));
}
