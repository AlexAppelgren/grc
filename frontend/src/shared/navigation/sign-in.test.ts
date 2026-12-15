import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { entraSignInHref, goToSignIn, isSigningInAgain, localPath, resetSignInForTests, setSigningInAgain, signInScreenHref } from './sign-in';

describe('sign-in addresses', () => {
  it('keeps a path of the app and turns anything else into the home page', () => {
    expect(localPath('/watch/c1')).toBe('/watch/c1');
    for (const other of ['https://evil.example/', '//evil.example', '/\\evil.example', 'watch', '', null, undefined]) {
      expect(localPath(other), String(other)).toBe('/');
    }
  });

  it('builds the sign-in screen and the API sign-in with returnTo', () => {
    expect(signInScreenHref('/admin/feedback')).toBe('/sign-in?returnTo=%2Fadmin%2Ffeedback');
    expect(signInScreenHref('/')).toBe('/sign-in');
    expect(signInScreenHref('//evil.example')).toBe('/sign-in');
    expect(entraSignInHref('/watch')).toBe('/api/v1/auth/sign-in?returnTo=%2Fwatch');
    expect(entraSignInHref(null)).toBe('/api/v1/auth/sign-in?returnTo=%2F');
  });
});

describe('goToSignIn', () => {
  beforeEach(() => resetSignInForTests());
  afterEach(() => vi.unstubAllGlobals());

  it('leaves once for the sign-in screen with the path only', () => {
    const assign = vi.fn();
    vi.stubGlobal('location', { pathname: '/inventory', search: '?q=secret', assign });
    goToSignIn();
    goToSignIn();
    expect(assign).toHaveBeenCalledExactlyOnceWith('/sign-in?returnTo=%2Finventory');
  });

  it('never sends the sign-in screen or the step-up popup to sign in', () => {
    const assign = vi.fn();
    for (const pathname of ['/sign-in', '/step-up-done']) {
      vi.stubGlobal('location', { pathname, assign });
      goToSignIn();
    }
    expect(assign).not.toHaveBeenCalled();
  });

  it('stays on the page while the person is asked to sign in again there, and leaves again once that is over', () => {
    const assign = vi.fn();
    vi.stubGlobal('location', { pathname: '/inventory', assign });
    setSigningInAgain(true);
    expect(isSigningInAgain()).toBe(true);
    goToSignIn();
    expect(assign).not.toHaveBeenCalled();
    setSigningInAgain(false);
    goToSignIn();
    expect(assign).toHaveBeenCalledExactlyOnceWith('/sign-in?returnTo=%2Finventory');
  });
});
