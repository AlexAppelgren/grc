import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import SignInPage from '@/app/(auth)/sign-in/page';
import StepUpDonePage from '@/app/(auth)/step-up-done/page';
import { STEP_UP_MESSAGE } from '@/components/auth/StepUpDone';
import { StepUpProvider, stepUpPopupUrl } from '@/components/auth/StepUpProvider';
import { identityKeys, useSession } from '@/features/identity/hooks';
import { installAdapter, queryWrapper, resetApiForTests } from '@/shared/testing/api-adapter';
import { isSigningInAgain } from '@/shared/navigation/sign-in';
import { api } from '@/shared/utils/api-client';

// Sign-in and step-up through Entra ID (SEB edition). The sign-in screen has
// one action, a plain link to the API's sign-in with the page the person
// asked for. The step-up prompt opens a popup at the API's step-up route on the
// person's click; the popup lands on /step-up-done, which tells its opener on
// this origin and closes. The original call is retried once.

const ME = '/api/v1/me';
const GUARDED = '/api/v1/tenant/ai';

afterEach(() => {
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

describe('the sign-in screen', () => {
  it('offers one action, to Entra ID, carrying the page the person asked for', async () => {
    render(await SignInPage({ searchParams: Promise.resolve({ returnTo: '/watch/c1' }) }));
    expect(screen.getByRole('heading', { level: 1, name: 'Sign in' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Sign in with Entra ID' })).toHaveAttribute('href', '/api/v1/auth/sign-in?returnTo=%2Fwatch%2Fc1');
    expect(screen.queryByRole('alert')).toBeNull();
    expect(screen.getAllByRole('link', { name: /Sign in/ })).toHaveLength(1);
  });

  it('never carries another origin, and ignores a repeated parameter', async () => {
    const view = render(await SignInPage({ searchParams: Promise.resolve({ returnTo: '//evil.example/x' }) }));
    expect(screen.getByRole('link', { name: 'Sign in with Entra ID' })).toHaveAttribute('href', '/api/v1/auth/sign-in?returnTo=%2F');
    view.unmount();
    render(await SignInPage({ searchParams: Promise.resolve({ returnTo: ['/a', '/b'] }) }));
    expect(screen.getByRole('link', { name: 'Sign in with Entra ID' })).toHaveAttribute('href', '/api/v1/auth/sign-in?returnTo=%2F');
  });

  it('says why a sign-in was refused: no role here, or a sign-in that did not go through', async () => {
    const view = render(await SignInPage({ searchParams: Promise.resolve({ error: 'no_access' }) }));
    expect(screen.getByRole('alert')).toHaveTextContent('your account has no role in this service');
    view.unmount();
    render(await SignInPage({ searchParams: Promise.resolve({ error: 'signin_failed' }) }));
    expect(screen.getByRole('alert')).toHaveTextContent('The sign-in did not go through.');
  });
});

describe('the step-up landing page', () => {
  const page = (query: Record<string, string> = {}) => StepUpDonePage({ searchParams: Promise.resolve(query) });

  it('tells the window that opened it, on this origin only, and closes', async () => {
    const postMessage = vi.fn();
    const close = vi.spyOn(window, 'close').mockImplementation(() => undefined);
    vi.stubGlobal('opener', { postMessage });
    render(await page());
    expect(postMessage).toHaveBeenCalledExactlyOnceWith({ type: STEP_UP_MESSAGE, ok: true }, window.location.origin);
    expect(close).toHaveBeenCalledOnce();
  });

  it('tells its opener that the step-up failed, whatever the code', async () => {
    const postMessage = vi.fn();
    const close = vi.spyOn(window, 'close').mockImplementation(() => undefined);
    vi.stubGlobal('opener', { postMessage });
    render(await page({ error: 'step_up_failed' }));
    expect(postMessage).toHaveBeenCalledExactlyOnceWith({ type: STEP_UP_MESSAGE, ok: false }, window.location.origin);
    expect(close).toHaveBeenCalledOnce();
  });

  it('says the confirmation arrived when nothing opened it', async () => {
    const close = vi.spyOn(window, 'close').mockImplementation(() => undefined);
    vi.stubGlobal('opener', null);
    render(await page());
    expect(screen.getByRole('heading', { name: 'Confirmation received' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(close).not.toHaveBeenCalled();
  });

  it('shows a failure, never "Confirmation received", when the window stays open on a failed step-up', async () => {
    vi.spyOn(window, 'close').mockImplementation(() => undefined);
    vi.stubGlobal('opener', null);
    render(await page({ error: 'signin_failed' }));
    expect(screen.getByRole('heading', { name: 'The confirmation did not go through' })).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Nothing was confirmed. Close this window and try again from the page you were on.');
    expect(screen.queryByText('Confirmation received')).toBeNull();
  });
});

describe('the step-up prompt', () => {
  const STEP_UP = { status: 403, data: { code: 'step_up_required', detail: 'Confirm this action by signing in again.', stepUpUrl: '/api/v1/auth/step-up' } };

  beforeEach(() => {
    resetApiForTests();
  });

  /** A guarded write the server refuses until the session holds a fresh step-up; GET /me says whether it does. */
  function server(fresh: () => boolean) {
    let writes = 0;
    return installAdapter((sent) => {
      if (sent.path === ME) return { status: 200, data: { user: { locale: 'en' }, organisation: { timezone: 'Europe/Stockholm' }, roles: [], platformRoles: [], permissions: [], stepUpValidUntil: fresh() ? '2999-01-01T00:00:00Z' : null } };
      writes += 1;
      return writes === 1 ? STEP_UP : { status: 200, data: { done: true } };
    });
  }

  function mount() {
    const { wrapper: Query } = queryWrapper();
    render(
      <Query>
        <StepUpProvider>
          <p>{'screen'}</p>
        </StepUpProvider>
      </Query>,
    );
  }

  it('builds the popup address back to the landing page', () => {
    expect(stepUpPopupUrl('/api/v1/auth/step-up')).toBe('/api/v1/auth/step-up?returnTo=%2Fstep-up-done');
    expect(stepUpPopupUrl('/api/v1/auth/step-up?x=1')).toBe('/api/v1/auth/step-up?x=1&returnTo=%2Fstep-up-done');
  });

  it('opens the popup on the person’s click and retries the call once the popup says it went through', async () => {
    const sent = server(() => true);
    const open = vi.spyOn(window, 'open').mockReturnValue(window);
    mount();
    const call = api.put(GUARDED, { enabled: true });
    const prompt = await screen.findByRole('dialog', { name: 'Confirm it is you' });
    expect(prompt).toHaveTextContent('Sign in again with Entra ID in the window that opens');
    expect(open).not.toHaveBeenCalled();
    fireEvent.click(within(prompt).getByRole('button', { name: 'Sign in with Entra ID' }));
    expect(open).toHaveBeenCalledExactlyOnceWith('/api/v1/auth/step-up?returnTo=%2Fstep-up-done', 'cw-step-up', 'popup,width=520,height=680');
    expect(within(prompt).getByText('Waiting for you to sign in in the other window…')).toBeInTheDocument();

    // A message from another origin, or of another shape, is not the popup's.
    act(() => {
      window.dispatchEvent(new MessageEvent('message', { data: { type: STEP_UP_MESSAGE, ok: true }, origin: 'https://evil.example', source: window }));
      window.dispatchEvent(new MessageEvent('message', { data: { type: 'other' }, origin: window.location.origin, source: window }));
    });
    expect(screen.getByRole('dialog', { name: 'Confirm it is you' })).toBeInTheDocument();

    act(() => {
      window.dispatchEvent(new MessageEvent('message', { data: { type: STEP_UP_MESSAGE, ok: true }, origin: window.location.origin, source: window }));
    });
    expect((await call).data).toEqual({ done: true });
    expect(sent.map((s) => [s.method, s.path])).toEqual([
      ['put', GUARDED],
      ['get', ME],
      ['put', GUARDED],
    ]);
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('says so when the popup reports a refused sign-in, and gives up on Cancel', async () => {
    server(() => false);
    vi.spyOn(window, 'open').mockReturnValue(window);
    const close = vi.spyOn(window, 'close').mockImplementation(() => undefined);
    mount();
    const call = api.put(GUARDED, { enabled: true }).catch((error: unknown) => error);
    const prompt = await screen.findByRole('dialog', { name: 'Confirm it is you' });
    fireEvent.click(within(prompt).getByRole('button', { name: 'Sign in with Entra ID' }));
    act(() => {
      window.dispatchEvent(new MessageEvent('message', { data: { type: STEP_UP_MESSAGE, ok: false }, origin: window.location.origin, source: window }));
    });
    expect(within(prompt).getByRole('alert')).toHaveTextContent('The confirmation did not go through.');
    fireEvent.click(within(prompt).getByRole('button', { name: 'Cancel' }));
    expect(close).not.toHaveBeenCalled();
    expect(await call).toMatchObject({ response: { status: 403 } });
  });

  it('says so when the browser blocks the popup', async () => {
    server(() => false);
    vi.spyOn(window, 'open').mockReturnValue(null);
    mount();
    void api.put(GUARDED, { enabled: true }).catch(() => undefined);
    const prompt = await screen.findByRole('dialog', { name: 'Confirm it is you' });
    fireEvent.click(within(prompt).getByRole('button', { name: 'Sign in with Entra ID' }));
    expect(within(prompt).getByRole('alert')).toHaveTextContent('Your browser blocked the sign-in window.');
  });

  it('checks the session when the popup closes without a word: goes on if the step-up is fresh, asks again if not', async () => {
    let fresh = false;
    server(() => fresh);
    const popup = { closed: false, close: vi.fn() };
    vi.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);
    mount();
    const call = api.put(GUARDED, { enabled: true });
    const prompt = await screen.findByRole('dialog', { name: 'Confirm it is you' });
    const button = within(prompt).getByRole('button', { name: 'Sign in with Entra ID' });

    fireEvent.click(button);
    expect(button).toBeDisabled();
    popup.closed = true;
    await waitFor(() => expect(button).toBeEnabled(), { timeout: 2_000 });

    fresh = true;
    popup.closed = false;
    fireEvent.click(button);
    popup.closed = true;
    expect((await call).data).toEqual({ done: true });
  });

  it('reads the session afresh when the popup closes, even when the page read it a moment ago', async () => {
    // The app's client keeps an answer 30 seconds (providers.tsx), and the page has just read
    // GET /me, from before the step-up. The popup can close before its message arrives.
    let fresh = false;
    server(() => fresh);
    const queryClient = new QueryClient({ defaultOptions: { queries: { staleTime: 30_000, retry: false } } });
    queryClient.setQueryData(identityKeys.me, { user: { locale: 'en' }, organisation: { timezone: 'Europe/Stockholm' }, roles: [], platformRoles: [], permissions: [], stepUpValidUntil: null });
    const popup = { closed: false, close: vi.fn() };
    vi.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);
    render(
      <QueryClientProvider client={queryClient}>
        <StepUpProvider>
          <p>{'screen'}</p>
        </StepUpProvider>
      </QueryClientProvider>,
    );
    const call = api.put(GUARDED, { enabled: true });
    const prompt = await screen.findByRole('dialog', { name: 'Confirm it is you' });
    fireEvent.click(within(prompt).getByRole('button', { name: 'Sign in with Entra ID' }));
    fresh = true;
    popup.closed = true;
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull(), { timeout: 2_000 });
    expect((await call).data).toEqual({ done: true });
  });

  it('closes the popup it opened when the person cancels', async () => {
    server(() => false);
    const popup = { closed: false, close: vi.fn() };
    vi.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);
    mount();
    void api.put(GUARDED, { enabled: true }).catch(() => undefined);
    const prompt = await screen.findByRole('dialog', { name: 'Confirm it is you' });
    fireEvent.click(within(prompt).getByRole('button', { name: 'Sign in with Entra ID' }));
    fireEvent.keyDown(prompt, { key: 'Escape' });
    expect(popup.close).toHaveBeenCalledOnce();
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });
});

// A session that ended while someone was writing (SPEC 4.1): the write's 401 asks them to
// sign in again on the page, the page stays, and the write is theirs to send again.
describe('signing in again after the session ended under a write', () => {
  const WRITE = '/api/v1/cases/c1/assessment';
  const anna = { user: { id: 'u1', locale: 'en' }, organisation: { timezone: 'Europe/Stockholm' }, roles: [], platformRoles: [], permissions: ['cases.work'], stepUpValidUntil: null };

  beforeEach(() => {
    resetApiForTests();
  });

  /** Every call answers 401 until someone signs in; GET /me then names `who`. */
  function server(who: () => typeof anna | null) {
    return installAdapter((sent) => {
      const person = who();
      if (person === null) return { status: 401, data: { code: 'unauthenticated', detail: 'Sign in to continue.' } };
      return sent.path === ME ? { status: 200, data: person } : { status: 200, data: { saved: true } };
    });
  }

  /** A screen behind the session gate: it holds the session read, as every signed-in screen does. */
  function Screen() {
    return <p>{useSession().me === null ? 'nobody' : 'screen'}</p>;
  }

  function mount() {
    const { wrapper: Query, queryClient } = queryWrapper();
    queryClient.setQueryData(['me'], anna);
    const assign = vi.fn();
    const reload = vi.fn();
    vi.stubGlobal('location', { origin: window.location.origin, pathname: '/watch/c1', assign, reload });
    render(
      <Query>
        <StepUpProvider>
          <Screen />
        </StepUpProvider>
      </Query>,
    );
    return { queryClient, assign, reload };
  }

  const popupSays = (ok: boolean) =>
    act(() => {
      window.dispatchEvent(new MessageEvent('message', { data: { type: STEP_UP_MESSAGE, ok }, origin: window.location.origin, source: window }));
    });

  it('keeps the page, opens the sign-in in a popup on the person’s click, and leaves the write to them', async () => {
    let signedIn: typeof anna | null = null;
    const sent = server(() => signedIn);
    const open = vi.spyOn(window, 'open').mockReturnValue(window);
    const { assign, reload } = mount();

    await expect(api.put(WRITE, { why: 'typed for half an hour' })).rejects.toMatchObject({ response: { status: 401 } });
    // A second write and a read that fail meanwhile share the one prompt and do not take the page away.
    await expect(api.post(WRITE, {})).rejects.toMatchObject({ response: { status: 401 } });
    await expect(api.get('/api/v1/changes')).rejects.toMatchObject({ response: { status: 401 } });
    const prompt = await screen.findByRole('dialog', { name: 'Your session has ended' });
    expect(prompt).toHaveTextContent('What you just sent was not saved.');
    expect(prompt).toHaveTextContent('this page keeps what you typed, and you can send it again');
    expect(screen.getAllByRole('dialog')).toHaveLength(1);
    expect(assign).not.toHaveBeenCalled();
    expect(open).not.toHaveBeenCalled();

    fireEvent.click(within(prompt).getByRole('button', { name: 'Sign in with Entra ID' }));
    expect(open).toHaveBeenCalledExactlyOnceWith('/api/v1/auth/sign-in?returnTo=%2Fstep-up-done', 'cw-step-up', 'popup,width=520,height=680');
    signedIn = { ...anna, permissions: ['cases.work', 'cases.triage'] };
    popupSays(true);
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    // The page goes on for the same person; nothing was sent again on their behalf.
    expect(isSigningInAgain()).toBe(false);
    expect(reload).not.toHaveBeenCalled();
    expect(assign).not.toHaveBeenCalled();
    expect(sent.filter((s) => s.method !== 'get').map((s) => s.method)).toEqual(['put', 'post']);
    expect((await api.put(WRITE, { why: 'typed for half an hour' })).data).toEqual({ saved: true });
  });

  it('loads the page afresh when another person signed in, so nobody works in someone else’s screens', async () => {
    let signedIn: typeof anna | null = null;
    server(() => signedIn);
    vi.spyOn(window, 'open').mockReturnValue(window);
    const { queryClient, reload } = mount();
    await expect(api.put(WRITE, {})).rejects.toMatchObject({ response: { status: 401 } });
    const prompt = await screen.findByRole('dialog', { name: 'Your session has ended' });
    fireEvent.click(within(prompt).getByRole('button', { name: 'Sign in with Entra ID' }));
    signedIn = { ...anna, user: { id: 'u2', locale: 'en' } };
    popupSays(true);
    await waitFor(() => expect(reload).toHaveBeenCalledOnce());
    expect(queryClient.getQueryData<typeof anna>(['me'])?.user.id).toBe('u1');
    // Until the page is gone it stays as it is: nothing sends it elsewhere first.
    expect(isSigningInAgain()).toBe(true);
  });

  it('asks again when the popup closes with nobody signed in, says so when the sign-in was refused, and stays on the page on Cancel', async () => {
    server(() => null);
    const popup = { closed: false, close: vi.fn() };
    vi.spyOn(window, 'open').mockReturnValue(popup as unknown as Window);
    const { assign } = mount();
    await expect(api.put(WRITE, {})).rejects.toMatchObject({ response: { status: 401 } });
    const prompt = await screen.findByRole('dialog', { name: 'Your session has ended' });
    const button = within(prompt).getByRole('button', { name: 'Sign in with Entra ID' });

    fireEvent.click(button);
    expect(button).toBeDisabled();
    popup.closed = true;
    await waitFor(() => expect(button).toBeEnabled(), { timeout: 2_000 });
    expect(isSigningInAgain()).toBe(true);

    popup.closed = false;
    vi.spyOn(window, 'open').mockReturnValue(window);
    fireEvent.click(button);
    popupSays(false);
    expect(within(prompt).getByRole('alert')).toHaveTextContent('The sign-in did not go through. Try again or cancel.');

    fireEvent.click(within(prompt).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(isSigningInAgain()).toBe(false);
    expect(assign).not.toHaveBeenCalled();
    expect(screen.getByText('screen')).toBeInTheDocument();
  });

  it('lets a step-up that was waiting give way, and confirms no step-up while the session is gone', async () => {
    let ended = false;
    installAdapter((sent) => {
      if (ended) return { status: sent.path === '/api/v1/guarded' ? 403 : 401, data: sent.path === '/api/v1/guarded' ? { code: 'step_up_required' } : { code: 'unauthenticated' } };
      return { status: 403, data: { code: 'step_up_required', stepUpUrl: '/api/v1/auth/step-up' } };
    });
    mount();
    const guarded = api.put(GUARDED, {}).catch((error: unknown) => error);
    await screen.findByRole('dialog', { name: 'Confirm it is you' });

    ended = true;
    await expect(api.put(WRITE, {})).rejects.toMatchObject({ response: { status: 401 } });
    expect(await guarded).toMatchObject({ response: { status: 403 } });
    expect(await screen.findByRole('dialog', { name: 'Your session has ended' })).toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: 'Confirm it is you' })).toBeNull();

    await expect(api.put('/api/v1/guarded', {})).rejects.toMatchObject({ response: { status: 403 } });
    expect(screen.getByRole('dialog', { name: 'Your session has ended' })).toBeInTheDocument();
  });
});
