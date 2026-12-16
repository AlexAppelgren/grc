// The audit log's screen model. The wire shapes are the generated
// components['schemas'][…] (src/types/api.generated.ts, from openapi.json);
// nothing is reshaped here, because the log is a ledger: the screen shows
// what the row holds.

import type { Page, PageQuery } from '@/features/tenant-admin/types';
import type { components } from '@/types/api.generated';

type Schemas = components['schemas'];

export type { Page, PageQuery };

/** The audited record's fields at the time, keyed by field name. */
export type AuditSnapshot = Schemas['AuditSnapshot'];

export type AuditEvent = Schemas['AuditEventRow'];

/** The filters of GET /audit-events. A record is `subjectType` and `subjectId`; `from` is inclusive and `to` exclusive. */
export interface AuditFilters {
  subjectType?: string;
  subjectId?: string;
  actorId?: string;
  from?: string;
  to?: string;
}

export type AuditQuery = AuditFilters & PageQuery;

/** One model call and what it produced (AUD-02). */
export type AiGeneration = Schemas['AiGenerationRow'];

/** The filters of GET /ai-generations: a purpose, a review state and one record. */
export interface AiLogFilters {
  purpose?: string;
  status?: string;
  subjectId?: string;
}

export type AiLogQuery = AiLogFilters & PageQuery;

/** The state of the background work: the events waiting for the worker and each scheduled job's last runs. */
export type SystemHealth = Schemas['SystemHealthOut'];
export type SystemHealthJob = Schemas['SystemHealthJob'];

/** One event the worker gave up. Its payload is never sent. */
export type DeadEvent = Schemas['DeadEventRow'];
