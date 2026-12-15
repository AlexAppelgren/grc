'use client';

import { useMutation, useQuery, useQueryClient, type UseMutationResult, type UseQueryResult } from '@tanstack/react-query';

import { identityKeys } from '@/features/identity/hooks';
import * as admin from '@/features/tenant-admin/api';
import type {
  LanguageRef,
  LoginEvent,
  Member,
  MemberSession,
  MemberUpdate,
  Page,
  PermissionRef,
  RoleCreate,
  RoleUpdate,
  Tenant,
  TenantRole,
  TenantUpdate,
} from '@/features/tenant-admin/types';

// Query keys and invalidation for the tenant admin screens (playbook 6.1).

export const adminKeys = {
  tenant: ['tenant'] as const,
  /** The prefix of every members read: invalidating it refreshes the list's pages and each member. */
  members: ['tenant', 'members'] as const,
  membersPage: (offset: number) => ['tenant', 'members', 'page', offset] as const,
  member: (userId: string) => ['tenant', 'members', userId] as const,
  memberSessions: (userId: string) => ['tenant', 'members', userId, 'sessions'] as const,
  roles: ['tenant', 'roles'] as const,
  securityLog: (offset: number, limit: number) => ['tenant', 'security-log', offset, limit] as const,
  permissions: ['reference', 'permissions'] as const,
  languages: ['reference', 'languages'] as const,
};

export const SECURITY_LOG_PAGE = 20;
/** The members list's page. */
export const MEMBERS_PAGE = 50;

export function useTenant(enabled = true): UseQueryResult<Tenant> {
  return useQuery({ queryKey: adminKeys.tenant, queryFn: admin.getTenant, enabled });
}

export function useUpdateTenant(): UseMutationResult<Tenant, unknown, TenantUpdate> {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (body) => admin.updateTenant(body),
    onSuccess: async (tenant) => {
      queryClient.setQueryData(adminKeys.tenant, tenant);
      await queryClient.invalidateQueries({ queryKey: identityKeys.me });
    },
  });
}

// A security change: the api client opens the step-up prompt on the server's step_up_required.
export function useSetTenantAi(): UseMutationResult<Tenant, unknown, boolean> {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: (enabled) => admin.setTenantAi(enabled), onSuccess: (tenant) => queryClient.setQueryData(adminKeys.tenant, tenant) });
}

// `enabled` is false while nobody is signed in: the shell's account menu reads
// this list, and a shell still on screen as a person signs out fetches nothing.
export function useLanguages(enabled = true): UseQueryResult<LanguageRef[]> {
  return useQuery({ queryKey: adminKeys.languages, queryFn: admin.listLanguages, staleTime: 5 * 60_000, enabled });
}

export function useMembers(offset: number): UseQueryResult<Page<Member>> {
  return useQuery({ queryKey: adminKeys.membersPage(offset), queryFn: () => admin.listMembers({ limit: MEMBERS_PAGE, offset }), placeholderData: (previous) => previous });
}

/** One member wherever they sit in the list; null when nobody has that id. */
export function useMember(userId: string): UseQueryResult<Member | null> {
  return useQuery({ queryKey: adminKeys.member(userId), queryFn: () => admin.findMember(userId) });
}

function useInvalidateMembers(): () => Promise<void> {
  const queryClient = useQueryClient();
  return async () => {
    await queryClient.invalidateQueries({ queryKey: adminKeys.members });
  };
}

export function useUpdateMember(): UseMutationResult<Member, unknown, { userId: string; body: MemberUpdate }> {
  const invalidate = useInvalidateMembers();
  return useMutation({ mutationFn: ({ userId, body }) => admin.updateMember(userId, body), onSuccess: () => invalidate() });
}

export function useMemberSessions(userId: string): UseQueryResult<MemberSession[]> {
  return useQuery({ queryKey: adminKeys.memberSessions(userId), queryFn: () => admin.listMemberSessions(userId), retry: false });
}

export function useRevokeMemberSessions(): UseMutationResult<void, unknown, string> {
  const queryClient = useQueryClient();
  const invalidate = useInvalidateMembers();
  return useMutation({
    mutationFn: (userId) => admin.revokeMemberSessions(userId),
    onSuccess: async (_result, userId) => {
      await invalidate();
      await queryClient.invalidateQueries({ queryKey: adminKeys.memberSessions(userId) });
    },
  });
}

export function useRoles(): UseQueryResult<TenantRole[]> {
  return useQuery({ queryKey: adminKeys.roles, queryFn: admin.listRoles });
}

export function usePermissionsReference(): UseQueryResult<PermissionRef[]> {
  return useQuery({ queryKey: adminKeys.permissions, queryFn: admin.listPermissions, staleTime: 5 * 60_000 });
}

function useInvalidateRoles(): () => Promise<void> {
  const queryClient = useQueryClient();
  return async () => {
    await queryClient.invalidateQueries({ queryKey: adminKeys.roles });
    await queryClient.invalidateQueries({ queryKey: adminKeys.members });
  };
}

export function useCreateRole(): UseMutationResult<TenantRole, unknown, RoleCreate> {
  const invalidate = useInvalidateRoles();
  return useMutation({ mutationFn: (body) => admin.createRole(body), onSuccess: () => invalidate() });
}

export function useUpdateRole(): UseMutationResult<TenantRole, unknown, { key: string; body: RoleUpdate }> {
  const invalidate = useInvalidateRoles();
  return useMutation({ mutationFn: ({ key, body }) => admin.updateRole(key, body), onSuccess: () => invalidate() });
}

export function useRetireRole(): UseMutationResult<TenantRole, unknown, string> {
  const invalidate = useInvalidateRoles();
  return useMutation({ mutationFn: (key) => admin.retireRole(key), onSuccess: () => invalidate() });
}


export function useSecurityLog(offset: number, limit: number = SECURITY_LOG_PAGE): UseQueryResult<Page<LoginEvent>> {
  return useQuery({ queryKey: adminKeys.securityLog(offset, limit), queryFn: () => admin.listSecurityLog({ offset, limit }), placeholderData: (previous) => previous });
}
