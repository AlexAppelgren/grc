'use client';

import { useMutation, useQuery, useQueryClient, type UseMutationResult, type UseQueryResult } from '@tanstack/react-query';

import * as governance from '@/features/governance/api';
import type { AiGeneration, AiLogQuery, AuditEvent, AuditQuery, DeadEvent, Page, SystemHealth } from '@/features/governance/types';

// Query keys for the audit log, the AI log and system health (playbook 6.1). The logs are
// append-only and read on demand, so nothing invalidates them. Handing a dead event back
// changes both system health reads, so it invalidates everything under `systemHealth.all`.

export const governanceKeys = {
  auditEvents: (query: AuditQuery) => ['audit-events', query] as const,
  aiGenerations: (query: AiLogQuery) => ['ai-generations', query] as const,
  systemHealth: {
    all: ['console', 'system-health'] as const,
    state: ['console', 'system-health', 'state'] as const,
    deadEvents: (offset: number) => ['console', 'system-health', 'dead-events', offset] as const,
  },
};

export const AUDIT_LOG_PAGE = 20;

export function useAuditEvents(query: AuditQuery): UseQueryResult<Page<AuditEvent>> {
  return useQuery({
    queryKey: governanceKeys.auditEvents(query),
    queryFn: () => governance.listAuditEvents(query),
    // A filter change keeps the previous page on screen instead of flashing
    // the loading state under the filters the person is still adjusting.
    placeholderData: (previous) => previous,
  });
}

export const AI_LOG_PAGE = 20;

export function useAiGenerations(query: AiLogQuery): UseQueryResult<Page<AiGeneration>> {
  return useQuery({
    queryKey: governanceKeys.aiGenerations(query),
    queryFn: () => governance.listAiGenerations(query),
    placeholderData: (previous) => previous,
  });
}

export function useSystemHealth(): UseQueryResult<SystemHealth> {
  return useQuery({ queryKey: governanceKeys.systemHealth.state, queryFn: governance.getSystemHealth });
}

export const DEAD_EVENTS_PAGE = 20;

export function useDeadEvents(offset: number): UseQueryResult<Page<DeadEvent>> {
  return useQuery({
    queryKey: governanceKeys.systemHealth.deadEvents(offset),
    queryFn: () => governance.listDeadEvents({ limit: DEAD_EVENTS_PAGE, offset }),
    placeholderData: (previous) => previous,
  });
}

export function useRetryDeadEvent(): UseMutationResult<void, unknown, string> {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: governance.retryDeadEvent, onSuccess: () => queryClient.invalidateQueries({ queryKey: governanceKeys.systemHealth.all }) });
}
