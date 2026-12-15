import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { installAdapter, queryWrapper, resetApiForTests } from '@/shared/testing/api-adapter';

import { AUDIT_LOG_PAGE, DEAD_EVENTS_PAGE, governanceKeys, useAuditEvents, useDeadEvents, useRetryDeadEvent, useSystemHealth } from './hooks';

// The read hook keys on the whole query, so a filter change is a new cache
// entry and the previous page stays on screen while it loads.

describe('governance hooks', () => {
  beforeEach(() => {
    resetApiForTests();
  });

  it('reads a page of the audit log, and a filtered page under its own key', async () => {
    const sent = installAdapter((s) => ({ status: 200, data: { items: s.params !== null && (s.params as { subjectType?: string }).subjectType === 'machine_principal' ? [{ id: 'e1' }] : [], total: 1 } }));
    const { wrapper } = queryWrapper();

    const all = renderHook(() => useAuditEvents({ limit: AUDIT_LOG_PAGE, offset: 0 }), { wrapper });
    await waitFor(() => expect(all.result.current.data).toEqual({ items: [], total: 1 }));

    const filtered = renderHook(() => useAuditEvents({ subjectType: 'machine_principal', limit: AUDIT_LOG_PAGE, offset: 0 }), { wrapper });
    await waitFor(() => expect(filtered.result.current.data).toEqual({ items: [{ id: 'e1' }], total: 1 }));

    expect(sent.map((s) => s.params)).toEqual([
      { limit: 20, offset: 0 },
      { subjectType: 'machine_principal', limit: 20, offset: 0 },
    ]);
    expect(governanceKeys.auditEvents({ limit: 20, offset: 0 })).toEqual(['audit-events', { limit: 20, offset: 0 }]);
  });

  it('reads system health and the events the worker gave up, and reads both again after one is handed back', async () => {
    let dead = [{ id: 'e1' }, { id: 'e2' }];
    const sent = installAdapter((s) => {
      if (s.method === 'post') {
        dead = dead.filter((event) => !s.path.includes(`/${event.id}/`));
        return { status: 204 };
      }
      return { status: 200, data: s.path.endsWith('/dead-events') ? { items: dead, total: dead.length } : { outboxPending: 0, outboxOldestPendingAt: null, outboxDead: dead.length, jobs: [] } };
    });
    const { wrapper } = queryWrapper();
    const view = renderHook(() => ({ health: useSystemHealth(), events: useDeadEvents(0), retry: useRetryDeadEvent() }), { wrapper });
    await waitFor(() => expect(view.result.current.health.data?.outboxDead).toBe(2));
    await waitFor(() => expect(view.result.current.events.data?.total).toBe(2));
    expect(sent.find((s) => s.path.endsWith('/dead-events'))?.params).toEqual({ limit: DEAD_EVENTS_PAGE, offset: 0 });

    await act(() => view.result.current.retry.mutateAsync('e1'));
    await waitFor(() => expect(view.result.current.health.data?.outboxDead).toBe(1));
    await waitFor(() => expect(view.result.current.events.data).toEqual({ items: [{ id: 'e2' }], total: 1 }));
    expect(governanceKeys.systemHealth.deadEvents(20)).toEqual(['console', 'system-health', 'dead-events', 20]);
  });
});
