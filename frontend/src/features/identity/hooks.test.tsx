import { renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { installAdapter, queryWrapper, resetApiForTests } from '@/shared/testing/api-adapter';

import {
  sessionStatusOf,
  signOutKey,
  stepUpFresh,
  useCheckStepUp,
  useFailedSignOut,
  useFormatContext,
  useRevokeSession,
  userLocaleOf,
  useSession,
  useSessions,
  useSetLanguage,
  useSignOut,
} from './hooks';
import type { Me } from './types';

// The hooks against the real query client and the one axios instance, with
// the network scripted per test.

const me: Me = {
  user: { id: 'u1', email: 'anna@example-bank.test', name: 'Anna', locale: 'sv' },
  organisation: { id: 'o1', name: 'SEB', timezone: 'Europe/Helsinki' },
  roles: [],
  permissions: ['watch.read'],
  platformRoles: [],
  stepUpValidUntil: null,
  counts: {
    triage: 0,
    proposals: 0,
    assignedToMe: 0,
    unreadNotifications: 0,
    signoffs: 0,
    riskAcceptances: 0,
    supportAccessRequests: 0,
    tenantReachRequests: 0,
  },
  lastVisitAt: null,
  notificationPrefs: null,
  headOf: [],
};

describe('identity hooks', () => {
  beforeEach(() => {
    resetApiForTests();
    vi.stubGlobal('location', { pathname: '/', assign: vi.fn() });
  });
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('useSession: the cookie session yields the person from one GET /me', async () => {
    const sent = installAdapter(() => ({ status: 200, data: me }));
    const { wrapper } = queryWrapper();
    const { result } = renderHook(() => useSession(), { wrapper });
    await waitFor(() => expect(result.current.status).toBe('signed-in'));
    expect(result.current.me?.organisation.name).toBe('SEB');
    expect(sent.map((s) => [s.method, s.path])).toEqual([['get', '/api/v1/me']]);
  });

  it('useSession: a 401 from /me is anonymous and other failures are errors', async () => {
    installAdapter(() => ({ status: 401 }));
    const { result } = renderHook(() => useSession(), { wrapper: queryWrapper().wrapper });
    await waitFor(() => expect(result.current.status).toBe('anonymous'));
    expect(result.current.me).toBeNull();

    resetApiForTests();
    installAdapter(() => ({ status: 500 }));
    const second = renderHook(() => useSession(), { wrapper: queryWrapper().wrapper });
    await waitFor(() => expect(second.result.current.status).toBe('error'));
    second.result.current.refetch();
  });

  it('sessionStatusOf and userLocaleOf are pure', () => {
    expect(sessionStatusOf({ isPending: true, isError: false, data: undefined })).toBe('loading');
    expect(sessionStatusOf({ isPending: false, isError: true, data: undefined })).toBe('error');
    expect(sessionStatusOf({ isPending: false, isError: false, data: null })).toBe('anonymous');
    expect(sessionStatusOf({ isPending: false, isError: false, data: undefined })).toBe('anonymous');
    expect(sessionStatusOf({ isPending: false, isError: false, data: me })).toBe('signed-in');
    expect(userLocaleOf(me)).toBe('sv');
    expect(userLocaleOf({ ...me, user: { ...me.user, locale: 'fi' } })).toBe('en');
    expect(userLocaleOf(null)).toBe('en');
  });

  it('useFormatContext follows the user language and the organisation timezone', async () => {
    installAdapter(() => ({ status: 200, data: me }));
    const { result } = renderHook(() => useFormatContext(), { wrapper: queryWrapper().wrapper });
    expect(result.current.timeZone).toBe('Europe/Stockholm');
    await waitFor(() => expect(result.current.timeZone).toBe('Europe/Helsinki'));
    expect(result.current.locale).toBe('sv');
  });

  it('stepUpFresh holds while stepUpValidUntil is ahead of now', () => {
    const now = Date.parse('2026-12-15T10:00:00Z');
    expect(stepUpFresh({ stepUpValidUntil: '2026-12-15T10:05:00Z' }, now)).toBe(true);
    expect(stepUpFresh({ stepUpValidUntil: '2026-12-15T09:55:00Z' }, now)).toBe(false);
    expect(stepUpFresh({ stepUpValidUntil: null }, now)).toBe(false);
    expect(stepUpFresh(null, now)).toBe(false);
  });

  it('useCheckStepUp reads GET /me again and answers whether the step-up is fresh', async () => {
    const until = new Date(Date.now() + 300_000).toISOString();
    let reads = 0;
    const sent = installAdapter(() => {
      reads += 1;
      return { status: 200, data: { ...me, stepUpValidUntil: reads === 1 ? null : until } };
    });
    const { wrapper } = queryWrapper();
    const session = renderHook(() => useSession(), { wrapper });
    await waitFor(() => expect(session.result.current.status).toBe('signed-in'));
    const check = renderHook(() => useCheckStepUp(), { wrapper });
    await expect(check.result.current()).resolves.toBe(true);
    expect(sent.filter((s) => s.path === '/api/v1/me')).toHaveLength(2);
  });

  it('useSignOut posts sign-out under its key, clears the cache, then hands on', async () => {
    const sent = installAdapter(() => ({ status: 204 }));
    const { wrapper, queryClient } = queryWrapper();
    queryClient.setQueryData(['me'], me);
    const then = vi.fn(() => expect(queryClient.getQueryData(['me'])).toBeUndefined());
    const { result } = renderHook(() => useSignOut(then), { wrapper });
    const settled = result.current.mutateAsync();
    await waitFor(() => expect(queryClient.isMutating({ mutationKey: signOutKey })).toBe(1));
    await settled;
    expect(sent.map((s) => s.path)).toEqual(['/api/v1/auth/sign-out']);
    expect(then).toHaveBeenCalledOnce();
  });

  it('useSignOut stays, keeps the cache and reports the failure when the server did not end the session', async () => {
    installAdapter(() => ({ status: 500 }));
    const then = vi.fn();
    const { wrapper, queryClient } = queryWrapper();
    queryClient.setQueryData(['me'], me);
    const failed = renderHook(() => useFailedSignOut(), { wrapper });
    expect(failed.result.current).toBeNull();
    const { result } = renderHook(() => useSignOut(then), { wrapper });
    await expect(result.current.mutateAsync()).rejects.toBeDefined();
    expect(then).not.toHaveBeenCalled();
    expect(queryClient.getQueryData(['me'])).toEqual(me);
    await waitFor(() => expect(failed.result.current).not.toBeNull());
  });

  it('useSignOut hands on when the server knows no session any more', async () => {
    installAdapter(() => ({ status: 401, data: { code: 'not_authenticated', detail: 'Sign in.' } }));
    const then = vi.fn();
    const { wrapper } = queryWrapper();
    const failed = renderHook(() => useFailedSignOut(), { wrapper });
    const { result } = renderHook(() => useSignOut(then), { wrapper });
    await expect(result.current.mutateAsync()).rejects.toBeDefined();
    expect(then).toHaveBeenCalledOnce();
    expect(failed.result.current).toBeNull();
  });

  it('sessions: list and revoke, with invalidation', async () => {
    const sent = installAdapter((s) => ({ status: s.method === 'delete' ? 204 : 200, data: [{ id: 's1', current: true }] }));
    const { wrapper } = queryWrapper();
    const sessions = renderHook(() => useSessions(), { wrapper });
    await waitFor(() => expect(sessions.result.current.data).toHaveLength(1));
    const revoke = renderHook(() => useRevokeSession(), { wrapper });
    await revoke.result.current.mutateAsync('s1');
    await waitFor(() => expect(sent.filter((s) => s.method === 'get' && s.path === '/api/v1/auth/sessions')).toHaveLength(2));
    expect(sent.some((s) => s.method === 'delete' && s.path === '/api/v1/auth/sessions/s1')).toBe(true);
    const disabled = renderHook(() => useSessions(false), { wrapper: queryWrapper().wrapper });
    expect(disabled.result.current.fetchStatus).toBe('idle');
  });

  it('useSetLanguage saves the language on the person and refetches every answer, the session with it, in that language', async () => {
    let locale = 'en';
    const sent = installAdapter((s) => {
      if (s.method === 'patch') locale = (s.body as { locale: string }).locale;
      return { status: 200, data: { ...me, user: { ...me.user, locale } } };
    });
    const { wrapper, queryClient } = queryWrapper();
    const session = renderHook(() => useSession(), { wrapper });
    await waitFor(() => expect(userLocaleOf(session.result.current.me)).toBe('en'));

    const setLanguage = renderHook(() => useSetLanguage(), { wrapper });
    await setLanguage.result.current.mutateAsync('sv');

    expect(sent.filter((s) => s.method === 'patch')).toEqual([expect.objectContaining({ path: '/api/v1/me', body: { locale: 'sv' } })]);
    // Settled only once every answer is back in the new language, so the switch never shows a mix.
    expect(userLocaleOf(queryClient.getQueryData<Me>(['me']) ?? null)).toBe('sv');
    await waitFor(() => expect(userLocaleOf(session.result.current.me)).toBe('sv'));
  });
});
