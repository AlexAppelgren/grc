import { beforeEach, describe, expect, it } from 'vitest';

import { installAdapter, resetApiForTests } from '@/shared/testing/api-adapter';

import * as identity from './api';

// Each wrapper hits its route with its method and body and returns `.data`.

describe('identity api', () => {
  beforeEach(() => {
    resetApiForTests();
  });

  it('reads and updates me, with the session cookie and never a bearer', async () => {
    const sent = installAdapter(() => ({ status: 200, data: { user: { id: 'u1' } } }));
    expect((await identity.getMe()).user.id).toBe('u1');
    await identity.updateMe({ name: 'Anna' });
    expect(sent.map((s) => [s.method, s.path, s.authorization])).toEqual([
      ['get', '/api/v1/me', undefined],
      ['patch', '/api/v1/me', undefined],
    ]);
    expect(sent[1]?.body).toEqual({ name: 'Anna' });
  });

  it('lists and revokes the person’s own sessions on the API’s session routes', async () => {
    const sent = installAdapter((s) => ({ status: s.method === 'delete' ? 204 : 200, data: [] }));
    expect(await identity.listSessions()).toEqual([]);
    await identity.revokeSession('s 1');
    expect(sent.map((s) => [s.method, s.path])).toEqual([
      ['get', '/api/v1/auth/sessions'],
      ['delete', '/api/v1/auth/sessions/s%201'],
    ]);
  });
});
