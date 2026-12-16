import axios, { type AxiosError, type InternalAxiosRequestConfig } from 'axios';

import { goToSignIn, localPath } from '@/shared/navigation/sign-in';

// The single axios instance (playbook 2.3, 6.1). Never a second one, never
// raw fetch for API calls. Every call goes to this page's own origin, under
// /api, and the web server passes it on to the API (next.config.ts, D-134):
// the browser talks to one host, so no call is cross-origin and none needs a
// preflight, which a bank's proxy may refuse.
//
// Sessions (SEB edition, backend-dotnet/PORTING.md): the API is its own backend for frontend.
// Signing in with Entra ID sets the HttpOnly session cookie `__Host-cw-session`,
// which the browser sends with every call; this page never holds a token. A
// 401 from any call means the session is gone, and the person is sent to sign
// in again with the page they were on. A write is the exception: the person is
// asked to sign in again on the page itself, so what they typed stays, and
// they send it again themselves; this client never re-sends a write for a
// session that ended. Step-up per playbook 4.2 as amended: a
// 403 `step_up_required` opens the Entra ID sign-in in a popup at the problem's
// `stepUpUrl`, and the request is retried once after it.

declare module 'axios' {
  export interface AxiosRequestConfig {
    /** Version of the record being written; sent as `If-Match` so a stale write is refused (playbook 4.3). */
    version?: number | string;
    /** Internal: the request has already been retried once after a step-up. */
    retriedAfterStepUp?: boolean;
  }
}

export const SIGN_OUT_PATH = '/api/v1/auth/sign-out';
export const STEP_UP_PATH = '/api/v1/auth/step-up';
export const STEP_UP_REQUIRED_CODE = 'step_up_required';

/** A value as one path segment: an id, a key or a number with `/` or `?` in it stays one segment. */
export function segment(value: string | number): string {
  return encodeURIComponent(String(value));
}

export function pathOf(config: { url?: string; baseURL?: string }): string {
  const url = config.url ?? '';
  try {
    return new URL(url, config.baseURL || 'http://request.local').pathname;
  } catch {
    return url;
  }
}

const WRITE_METHODS = new Set(['post', 'put', 'patch', 'delete']);

export function isWrite(method: string | undefined): boolean {
  return WRITE_METHODS.has((method ?? 'get').toLowerCase());
}

export function newRequestId(): string {
  if (typeof globalThis.crypto?.randomUUID === 'function') return globalThis.crypto.randomUUID();
  // Correlation only, never security: a readable fallback for old runtimes.
  return `req-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
}

export const api = axios.create({
  withCredentials: true,
  headers: { Accept: 'application/json' },
});

/** Ends this browser's session on the server; the cookie goes with it. The Entra ID session is not touched. */
export async function signOut(): Promise<void> {
  await api.post(SIGN_OUT_PATH, null);
}

/** Runs the step-up at `stepUpUrl`; resolves true once Entra ID confirmed the person again. */
export type StepUpHandler = (stepUpUrl: string) => Promise<boolean>;

let stepUpHandler: StepUpHandler | null = null;

export function setStepUpHandler(handler: StepUpHandler | null): void {
  stepUpHandler = handler;
}

/** Asks the person to sign in again where they are, after a write found the session ended. */
export type SessionEndedHandler = () => void;

let sessionEndedHandler: SessionEndedHandler | null = null;

export function setSessionEndedHandler(handler: SessionEndedHandler | null): void {
  sessionEndedHandler = handler;
}

function problemBody(error: AxiosError): Record<string, unknown> {
  const body: unknown = error.response?.data;
  return typeof body === 'object' && body !== null ? (body as Record<string, unknown>) : {};
}

export function isStepUpRequired(error: AxiosError): boolean {
  return error.response?.status === 403 && problemBody(error).code === STEP_UP_REQUIRED_CODE;
}

/**
 * Where the step-up runs: the problem's `stepUpUrl` when it is a path of this
 * origin, else the API's own route. The body comes from the network, so a full
 * address in it is never opened.
 */
export function stepUpUrlOf(error: AxiosError): string {
  const url = problemBody(error).stepUpUrl;
  return typeof url === 'string' && localPath(url) === url && url !== '/' ? url : STEP_UP_PATH;
}

// Tests reset the module-level state between cases.
export function resetApiClientForTests(): void {
  stepUpHandler = null;
  sessionEndedHandler = null;
}

api.interceptors.request.use((config: InternalAxiosRequestConfig) => {
  config.headers.set('X-Request-ID', newRequestId());
  if (config.version !== undefined && isWrite(config.method)) {
    config.headers.set('If-Match', `"${String(config.version)}"`);
  }
  return config;
});

api.interceptors.response.use(
  (response) => response,
  async (error: AxiosError) => {
    const config = error.config;
    if (config === undefined) throw error;

    if (error.response?.status === 401) {
      // Signing out of a session that has already ended is the sign-out done, not a write to keep.
      if (isWrite(config.method) && pathOf(config) !== SIGN_OUT_PATH) sessionEndedHandler?.();
      goToSignIn();
      throw error;
    }

    if (isStepUpRequired(error) && config.retriedAfterStepUp !== true && stepUpHandler !== null) {
      const confirmed = await stepUpHandler(stepUpUrlOf(error));
      if (!confirmed) throw error;
      config.retriedAfterStepUp = true;
      return api.request(config);
    }

    throw error;
  },
);
