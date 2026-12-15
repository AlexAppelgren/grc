import { describe, expect, it } from 'vitest';

import { frontDoor } from './front-door';

describe('the front door', () => {
  it('sends the old public page to sign-in for good, signed in or not', () => {
    for (const signedIn of [false, true]) {
      expect(frontDoor('/welcome', signedIn)).toEqual({ to: '/sign-in', status: 308 });
      expect(frontDoor('/welcome/anything', signedIn)).toEqual({ to: '/sign-in', status: 308 });
    }
  });

  it('sends the root to sign-in only for a browser without a session', () => {
    expect(frontDoor('/', false)).toEqual({ to: '/sign-in', status: 307 });
    expect(frontDoor('/', true)).toBeNull();
  });

  it('leaves every other address to the app and its gate', () => {
    for (const path of ['/sign-in', '/inventory', '/welcomes', '/console', '/robots.txt', '/step-up-done']) expect(frontDoor(path, false)).toBeNull();
  });
});
