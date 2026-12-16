import type { AxiosAdapter, AxiosResponse, InternalAxiosRequestConfig } from 'axios';
import { AxiosError } from 'axios';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { resetSignInForTests, setSigningInAgain } from '@/shared/navigation/sign-in';

import {
  api,
  isStepUpRequired,
  isWrite,
  newRequestId,
  pathOf,
  resetApiClientForTests,
  segment,
  setSessionEndedHandler,
  setStepUpHandler,
  SIGN_OUT_PATH,
  signOut,
  STEP_UP_PATH,
  STEP_UP_REQUIRED_CODE,
  stepUpUrlOf,
} from './api-client';

// The adapter replaces the network: each test scripts what the server
// answers per call, and the test reads what the client sent.

interface Sent {
  method: string;
  path: string;
  headers: Record<string, string | undefined>;
}

function respond(config: InternalAxiosRequestConfig, status: number, data: unknown): AxiosResponse {
  return { data, status, statusText: String(status), headers: {}, config };
}

function install(script: (sent: Sent, index: number) => { status: number; data?: unknown }): Sent[] {
  const sent: Sent[] = [];
  const adapter: AxiosAdapter = async (config) => {
    const record: Sent = {
      method: (config.method ?? 'get').toLowerCase(),
      path: pathOf(config),
      headers: {
        authorization: config.headers.get('Authorization') as string | undefined,
        requestId: config.headers.get('X-Request-ID') as string | undefined,
        ifMatch: config.headers.get('If-Match') as string | undefined,
      },
    };
    sent.push(record);
    const answer = script(record, sent.length - 1);
    const response = respond(config, answer.status, answer.data ?? {});
    if (answer.status >= 400) throw new AxiosError(`status ${answer.status}`, String(answer.status), config, undefined, response);
    return response;
  };
  api.defaults.adapter = adapter;
  return sent;
}

function stepUpError(data: unknown): AxiosError {
  const config = { headers: {} } as InternalAxiosRequestConfig;
  return new AxiosError('x', '403', config, undefined, respond(config, 403, data));
}

describe('api-client', () => {
  let assign: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    resetApiClientForTests();
    resetSignInForTests();
    assign = vi.fn();
    vi.stubGlobal('location', { pathname: '/watch', assign });
  });
  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('classifies write methods and reads a path from any address', () => {
    expect(isWrite('POST')).toBe(true);
    expect(isWrite('patch')).toBe(true);
    expect(isWrite(undefined)).toBe(false);
    expect(pathOf({ url: 'https://api.example/api/v1/x?y=1' })).toBe('/api/v1/x');
    expect(pathOf({ url: '/api/v1/x', baseURL: 'http://localhost:8000' })).toBe('/api/v1/x');
    expect(pathOf({})).toBe('/');
    expect(pathOf({ url: 'http://[bad' })).toBe('http://[bad');
    expect(newRequestId()).not.toBe(newRequestId());
  });

  it('falls back to a readable request id without crypto.randomUUID', () => {
    const original = globalThis.crypto.randomUUID;
    Object.defineProperty(globalThis.crypto, 'randomUUID', { value: undefined, configurable: true });
    try {
      expect(newRequestId()).toMatch(/^req-/);
    } finally {
      Object.defineProperty(globalThis.crypto, 'randomUUID', { value: original, configurable: true });
    }
  });

  it('sends the cookie, a request id and never a bearer', async () => {
    const sent = install(() => ({ status: 200, data: { ok: true } }));
    const response = await api.get('/api/v1/watch/changes');
    expect(response.data).toEqual({ ok: true });
    expect(api.defaults.withCredentials).toBe(true);
    expect(sent.map((s) => s.path)).toEqual(['/api/v1/watch/changes']);
    expect(sent[0]?.headers.authorization).toBeUndefined();
    expect(sent[0]?.headers.requestId).toBeTruthy();
  });

  it('sends the person to sign in with the page they were on on a 401, once, and passes the error on', async () => {
    install(() => ({ status: 401, data: { code: 'unauthenticated' } }));
    await expect(api.get('/api/v1/a')).rejects.toMatchObject({ response: { status: 401 } });
    await expect(api.get('/api/v1/b')).rejects.toMatchObject({ response: { status: 401 } });
    expect(assign).toHaveBeenCalledExactlyOnceWith('/sign-in?returnTo=%2Fwatch');
  });

  it('asks the person to sign in again where they are when a write finds the session ended, and never sends the write again', async () => {
    const sent = install(() => ({ status: 401, data: { code: 'unauthenticated' } }));
    const asked = vi.fn(() => setSigningInAgain(true));
    setSessionEndedHandler(asked);
    await expect(api.post('/api/v1/cases/c1/assessment', { why: 'typed' })).rejects.toMatchObject({ response: { status: 401 } });
    expect(asked).toHaveBeenCalledOnce();
    // A read that fails while the person is being asked does not take the page away either.
    await expect(api.get('/api/v1/me')).rejects.toMatchObject({ response: { status: 401 } });
    expect(asked).toHaveBeenCalledOnce();
    expect(assign).not.toHaveBeenCalled();
    expect(sent.map((s) => s.method)).toEqual(['post', 'get']);
  });

  it('still leaves for the sign-in screen on a write when nothing takes the ended session over, and never asks on a read or on signing out', async () => {
    install(() => ({ status: 401, data: { code: 'unauthenticated' } }));
    await expect(api.post('/api/v1/a', {})).rejects.toMatchObject({ response: { status: 401 } });
    expect(assign).toHaveBeenCalledExactlyOnceWith('/sign-in?returnTo=%2Fwatch');

    const asked = vi.fn();
    setSessionEndedHandler(asked);
    await expect(api.get('/api/v1/b')).rejects.toMatchObject({ response: { status: 401 } });
    await expect(signOut()).rejects.toMatchObject({ response: { status: 401 } });
    expect(asked).not.toHaveBeenCalled();
  });

  it('passes other errors through untouched', async () => {
    install(() => ({ status: 500 }));
    await expect(api.get('/api/v1/a')).rejects.toMatchObject({ response: { status: 500 } });
    expect(assign).not.toHaveBeenCalled();
  });

  it('passes an error with no request config through', async () => {
    const adapter: AxiosAdapter = async () => {
      throw new AxiosError('lost');
    };
    api.defaults.adapter = adapter;
    await expect(api.get('/api/v1/a')).rejects.toMatchObject({ message: 'lost' });
  });

  it('sends If-Match on writes when the caller passes a version, never on reads', async () => {
    const sent = install(() => ({ status: 200, data: {} }));
    await api.patch('/api/v1/obligations/1', { x: 1 }, { version: 7 });
    await api.get('/api/v1/obligations/1', { version: 7 });
    await api.post('/api/v1/obligations', { x: 1 });
    expect(sent[0]?.headers.ifMatch).toBe('"7"');
    expect(sent[1]?.headers.ifMatch).toBeUndefined();
    expect(sent[2]?.headers.ifMatch).toBeUndefined();
  });

  it('opens the step-up at the problem stepUpUrl on 403 step_up_required and retries once when it succeeds', async () => {
    const asked: string[] = [];
    setStepUpHandler(async (url) => {
      asked.push(url);
      return true;
    });
    const sent = install((_, index) =>
      index === 0 ? { status: 403, data: { code: STEP_UP_REQUIRED_CODE, detail: 'Confirm first', stepUpUrl: '/api/v1/auth/step-up' } } : { status: 200, data: { ok: true } },
    );
    const response = await api.patch('/api/v1/feedback/f1', { statusKey: 'done' }, { version: 3 });
    expect(response.data).toEqual({ ok: true });
    expect(asked).toEqual(['/api/v1/auth/step-up']);
    expect(sent.map((s) => s.path)).toEqual(['/api/v1/feedback/f1', '/api/v1/feedback/f1']);
    expect(sent[1]?.headers.ifMatch).toBe('"3"');
  });

  it('gives up when the person cancels the step-up, and never retries twice', async () => {
    let calls = 0;
    setStepUpHandler(async () => {
      calls += 1;
      return calls > 1;
    });
    const sent = install(() => ({ status: 403, data: { code: STEP_UP_REQUIRED_CODE } }));
    await expect(api.post('/api/v1/tenant/roles', {})).rejects.toMatchObject({ response: { status: 403 } });
    expect(sent).toHaveLength(1);
    await expect(api.post('/api/v1/tenant/roles', {})).rejects.toMatchObject({ response: { status: 403 } });
    expect(sent).toHaveLength(3);
    expect(calls).toBe(2);
  });

  it('leaves other 403s and a missing handler alone', async () => {
    const sent = install(() => ({ status: 403, data: { code: 'permission_denied' } }));
    await expect(api.get('/api/v1/tenant/members')).rejects.toBeTruthy();
    setStepUpHandler(async () => true);
    await expect(api.get('/api/v1/tenant/members')).rejects.toBeTruthy();
    setStepUpHandler(null);
    install(() => ({ status: 403, data: { code: STEP_UP_REQUIRED_CODE } }));
    await expect(api.get('/api/v1/tenant/members')).rejects.toBeTruthy();
    expect(sent).toHaveLength(2);
    expect(isStepUpRequired(stepUpError('text'))).toBe(false);
  });

  it('opens only a path of this origin from the problem body, else the API route', () => {
    expect(stepUpUrlOf(stepUpError({ code: STEP_UP_REQUIRED_CODE, stepUpUrl: '/api/v1/auth/step-up' }))).toBe('/api/v1/auth/step-up');
    for (const stepUpUrl of ['https://evil.example/step-up', '//evil.example', '/', '/\\evil', 42, undefined]) {
      expect(stepUpUrlOf(stepUpError({ code: STEP_UP_REQUIRED_CODE, stepUpUrl })), String(stepUpUrl)).toBe(STEP_UP_PATH);
    }
  });

  it('signOut posts to the server', async () => {
    const sent = install(() => ({ status: 204 }));
    await signOut();
    expect(sent.map((s) => [s.method, s.path])).toEqual([['post', SIGN_OUT_PATH]]);
  });
});

describe('segment', () => {
  it('keeps an id, a key or a number one path segment, whatever it holds', () => {
    expect(segment('a/b?c')).toBe('a%2Fb%3Fc');
    expect(segment('ob-1')).toBe('ob-1');
    expect(segment(2)).toBe('2');
  });
});
