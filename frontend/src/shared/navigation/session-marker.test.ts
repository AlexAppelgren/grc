import { describe, expect, it } from 'vitest';

import { holdsSession } from './session-marker';

describe('the session hint', () => {
  it('reads the API session cookie under either of its names', () => {
    const jar = (...names: string[]) => ({ has: (name: string) => names.includes(name) });
    expect(holdsSession(jar('__Host-cw-session'))).toBe(true);
    expect(holdsSession(jar('cw-session'))).toBe(true);
    expect(holdsSession(jar('cw_signed_in', 'theme'))).toBe(false);
  });
});
