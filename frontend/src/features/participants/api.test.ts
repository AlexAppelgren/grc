import { beforeEach, describe, expect, it } from 'vitest';

import { installAdapter, resetApiForTests } from '@/shared/testing/api-adapter';

import * as participants from './api';

// Each wrapper hits its route with its method, body and query, and returns `.data`.

describe('participants api', () => {
  beforeEach(() => {
    resetApiForTests();
  });

  it('reads, adds and removes on one route per verb, naming the record in the query or the body', async () => {
    const sent = installAdapter((s) => ({ status: s.method === 'delete' ? 204 : 200, data: s.method === 'get' ? { items: [{ id: s.path }], total: 1 } : { ok: s.path } }));
    const onObligation = { subjectType: 'obligation', subjectId: 'ob1' } as const;
    const onCase = { subjectType: 'change', subjectId: 'ch1' } as const;
    expect(await participants.listParticipants(onObligation)).toEqual({ items: [{ id: '/api/v1/participants' }], total: 1 });
    await participants.addParticipant(onObligation, { teamKey: 'legal' });
    await participants.removeParticipant(onObligation, 'p 1');
    await participants.listParticipants(onCase);
    await participants.addParticipant(onCase, { userId: 'u1' });
    await participants.removeParticipant(onCase, 'p 1');
    expect(sent.map((s) => [s.method, s.path, s.params, s.body])).toEqual([
      ['get', '/api/v1/participants', { ...onObligation, limit: 100, offset: 0 }, null],
      ['post', '/api/v1/participants', null, { ...onObligation, teamKey: 'legal' }],
      ['delete', '/api/v1/participants/p%201', onObligation, null],
      ['get', '/api/v1/participants', { ...onCase, limit: 100, offset: 0 }, null],
      ['post', '/api/v1/participants', null, { ...onCase, userId: 'u1' }],
      ['delete', '/api/v1/participants/p%201', onCase, null],
    ]);
  });

  it('reads everyone taking part, past the first page when the organisation allows more than one page holds', async () => {
    const everyone = Array.from({ length: 130 }, (_, i) => ({ id: `p${i}` }));
    const sent = installAdapter((s) => {
      const { limit, offset } = s.params as { limit: number; offset: number };
      return { status: 200, data: { items: everyone.slice(offset, offset + limit), total: everyone.length } };
    });
    const all = await participants.listParticipants({ subjectType: 'change', subjectId: 'ch1' });
    expect(all.items).toHaveLength(130);
    expect(all.total).toBe(130);
    expect(sent.map((s) => s.params)).toEqual([
      { subjectType: 'change', subjectId: 'ch1', limit: 100, offset: 0 },
      { subjectType: 'change', subjectId: 'ch1', limit: 100, offset: 100 },
    ]);
  });
});
