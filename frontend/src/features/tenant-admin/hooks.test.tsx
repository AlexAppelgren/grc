import { renderHook, waitFor, type RenderHookResult } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { installAdapter, queryWrapper, resetApiForTests } from '@/shared/testing/api-adapter';

import {
  MEMBERS_PAGE,
  adminKeys,
  useCreateRole,
  useLanguages,
  useMember,
  useMembers,
  useMemberSessions,
  usePermissionsReference,
  useRetireRole,
  useRevokeMemberSessions,
  useRoles,
  useSecurityLog,
  useSetTenantAi,
  useTenant,
  useUpdateMember,
  useUpdateRole,
  useUpdateTenant,
} from './hooks';

// Every hook hits its route and invalidates what the screens read next.

const page = { items: [], total: 0 };

async function settled<T>(rendered: RenderHookResult<{ data: T | undefined }, unknown>): Promise<T> {
  await waitFor(() => expect(rendered.result.current.data).toBeDefined());
  return rendered.result.current.data as T;
}

describe('tenant-admin hooks', () => {
  beforeEach(() => {
    resetApiForTests();
  });

  it('tenant: switching AI writes the answer into the cache', async () => {
    const sent = installAdapter(() => ({ status: 200, data: { id: 't1', aiEnabled: false } }));
    const { wrapper, queryClient } = queryWrapper();
    const toggle = renderHook(() => useSetTenantAi(), { wrapper });
    await toggle.result.current.mutateAsync(false);
    expect(queryClient.getQueryData(adminKeys.tenant)).toEqual({ id: 't1', aiEnabled: false });
    expect(sent.map((s) => [s.method, s.path, s.body])).toEqual([['put', '/api/v1/tenant/ai', { enabled: false }]]);
  });

  it('tenant: reads, and an update writes the answer into the cache and refreshes me', async () => {
    const sent = installAdapter((s) => ({ status: 200, data: s.method === 'get' ? { id: 't1', name: 'Old' } : { id: 't1', name: 'New' } }));
    const { wrapper, queryClient } = queryWrapper();
    expect(await settled(renderHook(() => useTenant(), { wrapper }))).toEqual({ id: 't1', name: 'Old' });
    const update = renderHook(() => useUpdateTenant(), { wrapper });
    await update.result.current.mutateAsync({ name: 'New' });
    expect(queryClient.getQueryData(adminKeys.tenant)).toEqual({ id: 't1', name: 'New' });
    expect(sent.map((s) => [s.method, s.path])).toEqual([
      ['get', '/api/v1/tenant'],
      ['patch', '/api/v1/tenant'],
    ]);
    expect(await settled(renderHook(() => useLanguages(), { wrapper }))).toEqual({ id: 't1', name: 'Old' });
    // Signed out, the list is not asked for at all.
    expect(renderHook(() => useLanguages(false), { wrapper: queryWrapper().wrapper }).result.current.fetchStatus).toBe('idle');
  });

  it('members: lists one page at an offset, mutations invalidate the list', async () => {
    const sent = installAdapter((s) => ({ status: s.method === 'delete' ? 204 : 200, data: s.method === 'get' ? page : { userId: 'u1', id: 'i1' } }));
    const { wrapper } = queryWrapper();
    await settled(renderHook(() => useMembers(50), { wrapper }));
    expect(sent[0]?.params).toEqual({ limit: MEMBERS_PAGE, offset: 50 });

    await renderHook(() => useUpdateMember(), { wrapper }).result.current.mutateAsync({ userId: 'u1', body: { title: 'x' } });
    await renderHook(() => useRevokeMemberSessions(), { wrapper }).result.current.mutateAsync('u1');

    await waitFor(() => expect(sent.filter((s) => s.method === 'get' && s.path === '/api/v1/tenant/members').length).toBeGreaterThanOrEqual(2));
    const writes = sent.filter((s) => s.method !== 'get').map((s) => [s.method, s.path]);
    expect(writes).toEqual([
      ['patch', '/api/v1/tenant/members/u1'],
      ['delete', '/api/v1/tenant/members/u1/sessions'],
    ]);
  });

  it('one member: found by id past the first hundred, and null when nobody has the id', async () => {
    const sent = installAdapter((s) => {
      const offset = (s.params as { offset: number }).offset;
      return { status: 200, data: { items: [{ userId: offset === 100 ? 'u-late' : 'u-early' }], total: 101 } };
    });
    const { wrapper } = queryWrapper();
    expect(await settled(renderHook(() => useMember('u-late'), { wrapper }))).toEqual({ userId: 'u-late' });
    expect(sent.map((s) => s.params)).toEqual([
      { limit: 100, offset: 0 },
      { limit: 100, offset: 100 },
    ]);
    const nobody = renderHook(() => useMember('u-nobody'), { wrapper });
    await waitFor(() => expect(nobody.result.current.isSuccess).toBe(true));
    expect(nobody.result.current.data).toBeNull();
  });

  it('member sessions: reads one member and does not retry a 404', async () => {
    const sent = installAdapter(() => ({ status: 404, data: { code: 'not_found' } }));
    const { wrapper } = queryWrapper();
    const { result } = renderHook(() => useMemberSessions('other'), { wrapper });
    await waitFor(() => expect(result.current.isError).toBe(true));
    expect(sent).toHaveLength(1);
    expect(sent[0]?.path).toBe('/api/v1/tenant/members/other/sessions');
  });

  it('roles: lists roles and the permission reference, creates, updates and retires', async () => {
    const sent = installAdapter((s) => ({ status: 200, data: s.method === 'get' ? [] : { key: 'r1' } }));
    const { wrapper } = queryWrapper();
    expect(await settled(renderHook(() => useRoles(), { wrapper }))).toEqual([]);
    expect(await settled(renderHook(() => usePermissionsReference(), { wrapper }))).toEqual([]);
    await renderHook(() => useCreateRole(), { wrapper }).result.current.mutateAsync({ key: 'r1', labels: { en: 'R' }, usageNote: '', permissions: ['cases.read'] });
    await renderHook(() => useUpdateRole(), { wrapper }).result.current.mutateAsync({ key: 'r1', body: { permissions: ['cases.read'] } });
    await renderHook(() => useRetireRole(), { wrapper }).result.current.mutateAsync('r1');
    await waitFor(() => expect(sent.filter((s) => s.method === 'get' && s.path === '/api/v1/tenant/roles').length).toBeGreaterThanOrEqual(2));
    expect(sent.filter((s) => s.method !== 'get').map((s) => [s.method, s.path])).toEqual([
      ['post', '/api/v1/tenant/roles'],
      ['patch', '/api/v1/tenant/roles/r1'],
      ['post', '/api/v1/tenant/roles/r1/retire'],
    ]);
  });

  it('the security log', async () => {
    const sent = installAdapter(() => ({ status: 200, data: { items: [{ id: 1 }], total: 45 } }));
    const { wrapper } = queryWrapper();
    const log = renderHook(({ offset }) => useSecurityLog(offset), { wrapper, initialProps: { offset: 0 } });
    await waitFor(() => expect(log.result.current.data?.total).toBe(45));
    log.rerender({ offset: 20 });
    expect(log.result.current.data?.total).toBe(45);
    await waitFor(() => expect(sent.filter((s) => s.path === '/api/v1/tenant/security-log')).toHaveLength(2));
    expect(sent.filter((s) => s.path === '/api/v1/tenant/security-log').map((s) => s.params)).toEqual([
      { offset: 0, limit: 20 },
      { offset: 20, limit: 20 },
    ]);
  });
});
