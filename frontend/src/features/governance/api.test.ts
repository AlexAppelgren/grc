import { beforeEach, describe, expect, it } from 'vitest';

import { installAdapter, resetApiForTests } from '@/shared/testing/api-adapter';

import * as governance from './api';

// The one wrapper hits GET /audit-events with the filters as query
// parameters and returns `.data`.

const event = {
  id: 'e1',
  createdAt: '2026-09-19T08:00:00Z',
  actor: { type: 'user', id: 'u1', label: 'Maria Lindqvist' },
  action: 'machine_principal.registered',
  subjectType: 'machine_principal',
  subjectId: 'k1',
  subjectTitle: 'GRC export sync',
  summary: 'An identity was registered.',
  before: {},
  after: { scopes: ['tenant:read'] },
  steppedUp: true,
};

describe('governance api', () => {
  beforeEach(() => {
    resetApiForTests();
  });

  it('reads the audit log with its filters and paging', async () => {
    const sent = installAdapter(() => ({ status: 200, data: { items: [event], total: 1 } }));
    expect(await governance.listAuditEvents({ limit: 20, offset: 0 })).toEqual({ items: [event], total: 1 });
    await governance.listAuditEvents({ subjectType: 'machine_principal', subjectId: 'k1', actorId: 'u1', from: '2026-09-01T00:00:00.000Z', to: '2026-09-20T00:00:00.000Z', limit: 20, offset: 20 });
    expect(sent.map((s) => [s.method, s.path, s.params, s.authorization])).toEqual([
      ['get', '/api/v1/audit-events', { limit: 20, offset: 0 }, undefined],
      [
        'get',
        '/api/v1/audit-events',
        { subjectType: 'machine_principal', subjectId: 'k1', actorId: 'u1', from: '2026-09-01T00:00:00.000Z', to: '2026-09-20T00:00:00.000Z', limit: 20, offset: 20 },
        undefined,
      ],
    ]);
  });

  it('reads system health and a page of the events the worker gave up, and hands one back with no body', async () => {
    const health = { outboxPending: 2, outboxOldestPendingAt: '2026-12-01T08:00:00Z', outboxDead: 1, jobs: [] };
    const dead = { id: 'e/1', topic: 'case.created', createdAt: '2026-12-01T07:00:00Z', attempts: 8, lastError: 'SmtpException' };
    const sent = installAdapter((s) => {
      if (s.method === 'post') return { status: 204 };
      return { status: 200, data: s.path.endsWith('/dead-events') ? { items: [dead], total: 1 } : health };
    });
    expect(await governance.getSystemHealth()).toEqual(health);
    expect(await governance.listDeadEvents({ limit: 20, offset: 40 })).toEqual({ items: [dead], total: 1 });
    await expect(governance.retryDeadEvent('e/1')).resolves.toBeUndefined();
    expect(sent.map((s) => [s.method, s.path, s.params, s.body])).toEqual([
      ['get', '/api/v1/console/system-health', null, null],
      ['get', '/api/v1/console/system-health/dead-events', { limit: 20, offset: 40 }, null],
      // The id is one path segment, whatever is in it.
      ['post', '/api/v1/console/system-health/dead-events/e%2F1/retry', null, null],
    ]);
  });
});
