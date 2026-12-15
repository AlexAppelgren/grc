'use client';

import { useMutation, useQuery, useQueryClient, type UseMutationResult, type UseQueryResult } from '@tanstack/react-query';

import type { Principal } from '@/features/machine-principals/presentation';
import { everyPage } from '@/features/shared/pages';
import { api, segment } from '@/shared/utils/api-client';
import type { components } from '@/types/api.generated';

// The identities the agents call with (SPEC 4.2, ID-10 as amended, AGT-01): each binds a
// Google service account or an Entra ID application to one agent definition with scopes,
// and everything its tokens write is recorded as that agent. There is no key: the identity
// lives in Google Cloud or Entra ID, and registering it here is what lets it in.

type Schemas = components['schemas'];

export type AgentPrincipalPage = Schemas['AgentPrincipalPage'];
export type AgentPrincipalInput = Schemas['AgentPrincipalInput'];

const PRINCIPALS = '/api/v1/agent-principals';

/**
 * The scopes an agent's identity may hold, every one the API takes. None writes to the
 * library (PRO-01): an agent proposes and another principal approves. A review agent holds
 * `proposals:review` and no filing scope, every other agent the reverse; the server refuses
 * the rest with scope_not_for_kind.
 */
export const AGENT_SCOPES = [
  'agent-runs:write',
  'sources:write',
  'changes:write',
  'proposals:write',
  'proposals:review',
  'search:read',
  'library:read',
  'upcoming:read',
  'tenant:read',
] as const;

/** Every identity, revoked ones included: the screen lists them all, so it reads every page. */
export async function listAgentPrincipals(): Promise<AgentPrincipalPage> {
  return everyPage(async (page) => (await api.get<AgentPrincipalPage>(PRINCIPALS, { params: page })).data);
}

export async function registerAgentPrincipal(body: AgentPrincipalInput): Promise<Principal> {
  return (await api.post<Principal>(PRINCIPALS, body)).data;
}

export async function revokeAgentPrincipal(principalId: string): Promise<Principal> {
  return (await api.post<Principal>(`${PRINCIPALS}/${segment(principalId)}/revoke`, {})).data;
}

export const agentPrincipalKeys = {
  list: ['console', 'agent-principals'] as const,
};

export function useAgentPrincipals(): UseQueryResult<AgentPrincipalPage> {
  return useQuery({ queryKey: agentPrincipalKeys.list, queryFn: listAgentPrincipals });
}

export function useRegisterAgentPrincipal(): UseMutationResult<Principal, unknown, AgentPrincipalInput> {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: registerAgentPrincipal, onSuccess: () => queryClient.invalidateQueries({ queryKey: agentPrincipalKeys.list }) });
}

export function useRevokeAgentPrincipal(): UseMutationResult<Principal, unknown, string> {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: revokeAgentPrincipal, onSuccess: () => queryClient.invalidateQueries({ queryKey: agentPrincipalKeys.list }) });
}
