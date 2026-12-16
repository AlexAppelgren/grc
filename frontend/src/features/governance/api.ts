import { api, segment } from '@/shared/utils/api-client';

import type { AiGeneration, AiLogQuery, AuditEvent, AuditQuery, DeadEvent, Page, PageQuery, SystemHealth } from './types';

// Thin typed wrappers returning `.data` (playbook 6.1). The audit log is the
// governance app's tenant route (AUD-01), and the AI log beside it (AUD-02).

const AUDIT_EVENTS = '/api/v1/audit-events';

export async function listAuditEvents(query: AuditQuery): Promise<Page<AuditEvent>> {
  return (await api.get<Page<AuditEvent>>(AUDIT_EVENTS, { params: query })).data;
}

const AI_GENERATIONS = '/api/v1/ai-generations';

export async function listAiGenerations(query: AiLogQuery): Promise<Page<AiGeneration>> {
  return (await api.get<Page<AiGeneration>>(AI_GENERATIONS, { params: query })).data;
}

// System health (the console's, under system.health): the worker's queue and the scheduled jobs.
const SYSTEM_HEALTH = '/api/v1/console/system-health';

export async function getSystemHealth(): Promise<SystemHealth> {
  return (await api.get<SystemHealth>(SYSTEM_HEALTH)).data;
}

export async function listDeadEvents(query: PageQuery): Promise<Page<DeadEvent>> {
  return (await api.get<Page<DeadEvent>>(`${SYSTEM_HEALTH}/dead-events`, { params: query })).data;
}

/** Hands an event the worker gave up back to it. Takes no body and answers nothing. */
export async function retryDeadEvent(eventId: string): Promise<void> {
  await api.post(`${SYSTEM_HEALTH}/dead-events/${segment(eventId)}/retry`, null);
}
