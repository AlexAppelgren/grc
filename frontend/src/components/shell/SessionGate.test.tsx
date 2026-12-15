import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { AxiosError, type AxiosAdapter, type AxiosResponse, type InternalAxiosRequestConfig } from 'axios';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { useSignOutToSignIn } from '@/components/shell/AccountMenu';
import { SessionGate } from '@/components/shell/SessionGate';
import type { Me } from '@/features/identity/types';
import { createT } from '@/shared/i18n';
import { queryWrapper, resetApiForTests } from '@/shared/testing/api-adapter';
import { api, pathOf } from '@/shared/utils/api-client';

// The gate against the real query client and the real sign-out: while the
// sign-out is pending the screens are down, so none of them asks the server
// for anything once the session has ended, and the move to the sign-in screen
// still runs although the menu that started it went down with them. That move
// is a page load, never the router's, so nothing the page held stays.

const nav = vi.hoisted(() => ({ replace: vi.fn(), leave: vi.fn(), assign: vi.fn() }));

vi.mock('next/navigation', () => ({
  useRouter: () => ({ replace: nav.replace, push: vi.fn() }),
}));

const t = createT('en');

const me: Me = {
  user: { id: 'u1', email: 'sara@example.test', name: 'Sara Lindqvist', locale: 'en' },
  organisation: { id: 'o1', name: 'Example Bank AB', timezone: 'Europe/Stockholm' },
  roles: [],
  permissions: ['watch.read'],
  platformRoles: [],
  stepUpValidUntil: null,
  counts: { triage: 0, proposals: 0, assignedToMe: 0, unreadNotifications: 0, signoffs: 0, riskAcceptances: 0, supportAccessRequests: 0, tenantReachRequests: 0 },
  lastVisitAt: null,
  notificationPrefs: null,
  headOf: [],
};

/** A screen with the account's sign out on it, as the rail's menu and the More sheet have. */
function Screen() {
  const { signOut } = useSignOutToSignIn();
  return (
    <button type="button" onClick={signOut}>
      {t('shell.signOut')}
    </button>
  );
}

/** The server holds the sign-out until the test answers it; anything else is refused. */
function holdSignOut(): { paths: string[]; answer: () => void } {
  const paths: string[] = [];
  let answer = () => {};
  const held = new Promise<void>((resolve) => {
    answer = resolve;
  });
  const adapter: AxiosAdapter = async (config) => {
    paths.push(pathOf(config));
    await held;
    const response: AxiosResponse = { data: null, status: 204, statusText: '204', headers: {}, config: config as InternalAxiosRequestConfig };
    return response;
  };
  api.defaults.adapter = adapter;
  return { paths, answer };
}

beforeEach(() => {
  resetApiForTests();
  nav.replace.mockReset();
  nav.leave.mockReset();
  nav.assign.mockReset();
  vi.stubGlobal('location', { pathname: '/watch', replace: nav.leave, assign: nav.assign });
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('SessionGate', () => {
  it('takes the screens down while a sign-out is pending, then loads the sign-in screen', async () => {
    const server = holdSignOut();
    const { queryClient } = queryWrapper();
    queryClient.setQueryData(['me'], me);
    render(
      <QueryClientProvider client={queryClient}>
        <SessionGate>
          <Screen />
        </SessionGate>
      </QueryClientProvider>,
    );

    fireEvent.click(screen.getByRole('button', { name: t('shell.signOut') }));

    // Pending: the screen, and the menu with it, is gone; the gate shows its loading state.
    await waitFor(() => expect(screen.queryByRole('button', { name: t('shell.signOut') })).not.toBeInTheDocument());
    expect(screen.getByRole('status')).toHaveTextContent(t('shell.loading'));
    expect(nav.leave).not.toHaveBeenCalled();

    // Settled: the move runs although the component that asked for it has unmounted.
    server.answer();
    await waitFor(() => expect(nav.leave).toHaveBeenCalledWith('/sign-in'));
    expect(nav.replace).not.toHaveBeenCalled();
    // Nothing but the sign-out is sent: the gate stays down once it went through and never asks who is
    // signed in again, which would answer 401 and send the person to sign in with the page they left.
    expect(server.paths).toEqual(['/api/v1/auth/sign-out']);
    expect(screen.getByRole('status')).toHaveTextContent(t('shell.loading'));
    expect(screen.queryByRole('button', { name: t('shell.signOut') })).not.toBeInTheDocument();
  });

  it('keeps the person on their screen and says so when the sign-out did not go through, and signs out on a second try', async () => {
    let answers = 0;
    const paths: string[] = [];
    api.defaults.adapter = async (config) => {
      paths.push(pathOf(config));
      answers += 1;
      const response: AxiosResponse = { data: answers === 1 ? { code: 'server_error', detail: 'Down.' } : null, status: answers === 1 ? 500 : 204, statusText: '', headers: {}, config: config as InternalAxiosRequestConfig };
      if (answers === 1) throw new AxiosError('status 500', '500', config as InternalAxiosRequestConfig, undefined, response);
      return response;
    };
    const { queryClient } = queryWrapper();
    queryClient.setQueryData(['me'], me);
    render(
      <QueryClientProvider client={queryClient}>
        <SessionGate>
          <Screen />
        </SessionGate>
      </QueryClientProvider>,
    );
    fireEvent.click(screen.getByRole('button', { name: t('shell.signOut') }));

    // The screen is back, the session and its cache with it, under a notice that says what happened.
    const notice = await screen.findByRole('alert');
    expect(notice).toHaveTextContent('The sign-out did not go through. You are still signed in on this browser.');
    expect(screen.getByRole('button', { name: t('shell.signOut') })).toBeInTheDocument();
    expect(queryClient.getQueryData(['me'])).toEqual(me);
    expect(nav.leave).not.toHaveBeenCalled();
    expect(nav.assign).not.toHaveBeenCalled();

    fireEvent.click(within(notice).getByRole('button', { name: 'Try again' }));
    await waitFor(() => expect(nav.leave).toHaveBeenCalledWith('/sign-in'));
    expect(paths.filter((path) => path === '/api/v1/auth/sign-out')).toHaveLength(2);
  });

  it('lets the person close the notice of a failed sign-out and go on working', async () => {
    api.defaults.adapter = async (config) => {
      const response: AxiosResponse = { data: { code: 'server_error', detail: 'Down.' }, status: 500, statusText: '', headers: {}, config: config as InternalAxiosRequestConfig };
      throw new AxiosError('status 500', '500', config as InternalAxiosRequestConfig, undefined, response);
    };
    const { queryClient } = queryWrapper();
    queryClient.setQueryData(['me'], me);
    render(
      <QueryClientProvider client={queryClient}>
        <SessionGate>
          <Screen />
        </SessionGate>
      </QueryClientProvider>,
    );
    fireEvent.click(screen.getByRole('button', { name: t('shell.signOut') }));
    fireEvent.click(within(await screen.findByRole('alert')).getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('alert')).toBeNull();
    expect(screen.getByRole('button', { name: t('shell.signOut') })).toBeInTheDocument();
  });

  it('sends a visitor without a session to sign in, back to the page they asked for, and shows no screen', async () => {
    const { queryClient } = queryWrapper();
    queryClient.setQueryData(['me'], null);
    render(
      <QueryClientProvider client={queryClient}>
        <SessionGate>
          <Screen />
        </SessionGate>
      </QueryClientProvider>,
    );

    await waitFor(() => expect(nav.assign).toHaveBeenCalledWith('/sign-in?returnTo=%2Fwatch'));
    expect(nav.replace).not.toHaveBeenCalled();
    expect(screen.getByRole('status')).toHaveTextContent(t('shell.loading'));
    expect(screen.queryByRole('button', { name: t('shell.signOut') })).not.toBeInTheDocument();
  });
});
