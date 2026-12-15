import type { PresentedPill } from '@/features/shared/presentation-types';
import { localeTags, type Locale, type MessageKey, type Translate } from '@/shared/i18n';
import { catalogs } from '@/shared/i18n/messages';
import { humaniseKey } from '@/shared/utils/format';

import type { AuditEvent, AuditSnapshot } from './types';

// Pills and derived facts for the audit log (AUD-01). The log is a ledger of
// machine facts: the action is the row's own key with its separators opened
// up, and the sentence a row carries is the server's `summary`. The record
// kind is a fixed list the API writes, so each has a name in the catalogs.
// Tone comes from the slot: a record kind is a neutral fact (`information`);
// a completed step-up is the strong end of the assurance scale the row
// records, so it is `positive`.

const ORDER = { subjectType: 0, steppedUp: 1 };

/**
 * Every record kind the API writes an audit row under: each subject type handed to
 * `AuditEntry` in backend-dotnet/src/ComplianceWatch.Api. There is one organisation, so
 * its log holds them all (SPEC section 2). audit-presentation.test.ts reads that code
 * and fails when the two lists differ, so a kind the API starts or stops writing is
 * noticed here.
 */
export const AUDIT_SUBJECT_TYPES: readonly string[] = [
  'action',
  'agent',
  'agent_access',
  'agent_run',
  'agent_version',
  'ai_generation',
  'app_user',
  'briefing',
  'calendar_feed',
  'case_obligation_link',
  'change',
  'change_case',
  'duty_occurrence',
  'email_message',
  'eval_question',
  'evidence',
  'export_job',
  'feedback',
  'footprint',
  'footprint_change_request',
  'gap',
  'instrument',
  'internal_item',
  'internal_link',
  'interpretation',
  'licence',
  'machine_principal',
  'membership',
  'notification',
  'obligation',
  'org_unit',
  'outbox_event',
  'participant',
  'problem_report',
  'product',
  'proposal',
  'provision',
  'recurring_duty',
  'register_entry',
  'register_lookup',
  'regulatory_change',
  'research_request',
  'scope_item',
  'search_index',
  'security_policy',
  'soa_unit',
  'source',
  'source_check',
  'source_fetch',
  'taxonomy_term',
  'team',
  'tenant',
  'tenant_agent',
  'tenant_agent_budget',
  'tenant_obligation',
  'tenant_obligation_scope',
  'tenant_reach',
  'tenant_reach_request',
  'tenant_role',
  'tenant_tag',
  'user',
  'user_session',
  'vocabulary',
  'vocabulary_suggestion',
  'watched_market',
];

/** A record kind in the reader's language. A kind the catalogs do not name yet reads as its key, so its rows still show. */
export function subjectTypeLabel(subjectType: string, t: Translate): string {
  const key = `admin.auditLog.subjectType.${subjectType}`;
  return Object.hasOwn(catalogs.en, key) ? t(key as MessageKey) : humaniseKey(subjectType);
}

/** The filter's choices, by name in the reader's language. */
export function subjectTypeOptions(t: Translate, locale: Locale): { value: string; label: string }[] {
  return AUDIT_SUBJECT_TYPES.map((value) => ({ value, label: subjectTypeLabel(value, t) })).sort((a, b) => a.label.localeCompare(b.label, localeTags[locale]));
}

export function actionLabel(action: string): string {
  return humaniseKey(action);
}

export function presentAuditEvent(event: Pick<AuditEvent, 'subjectType' | 'steppedUp'>, t: Translate): PresentedPill[] {
  const pills: PresentedPill[] = [
    { key: `subject:${event.subjectType}`, label: subjectTypeLabel(event.subjectType, t), tone: 'information', order: ORDER.subjectType },
  ];
  if (event.steppedUp) {
    pills.push({ key: 'stepped-up', label: t('admin.auditLog.steppedUp'), tone: 'positive', order: ORDER.steppedUp });
  }
  return pills;
}

/** One changed field of a row: the value as the snapshot holds it, `null` where the field was absent. */
export interface DiffRow {
  field: string;
  before: string | null;
  after: string | null;
}

/** A snapshot value as data: a string as written, anything else as its JSON. The column holds JSON, so everything in it stringifies. */
export function snapshotValue(value: unknown): string | null {
  if (value === undefined) return null;
  if (typeof value === 'string') return value;
  return JSON.stringify(value);
}

/** The fields that differ between the two snapshots, by field name. A field both sides agree on is not a change. */
export function diffRows(before: AuditSnapshot, after: AuditSnapshot): DiffRow[] {
  const fields = [...new Set([...Object.keys(before), ...Object.keys(after)])].sort();
  return fields
    .map((field) => ({ field, before: snapshotValue(before[field]), after: snapshotValue(after[field]) }))
    .filter((row) => row.before !== row.after);
}

// The UTC instant that local midnight falls on in `timeZone`: Intl reads the
// zone's clock at a candidate instant, and the difference is the offset to
// undo. Without this a filter in a zone ahead of UTC would drop the first
// hours of the day it was asked for.
function startOfDay(day: string, timeZone: string): string {
  const utcMidnight = Date.parse(`${day}T00:00:00Z`);
  const parts = new Intl.DateTimeFormat('en-GB', {
    timeZone,
    hour12: false,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  }).formatToParts(new Date(utcMidnight));
  const at = (type: string) => Number(parts.find((part) => part.type === type)?.value);
  // An hour of 24 is how some engines write midnight under hour12: false.
  const shown = Date.UTC(at('year'), at('month') - 1, at('day'), at('hour') % 24, at('minute'), at('second'));
  return new Date(2 * utcMidnight - shown).toISOString();
}

function nextDay(day: string): string {
  const date = new Date(`${day}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + 1);
  return date.toISOString().slice(0, 10);
}

/** A whole calendar day, as the date control writes one. Anything else is no bound at all. */
const DAY = /^\d{4}-\d{2}-\d{2}$/;

/**
 * The two instants a pair of calendar days means to the API: `from` is the
 * start of the first day and `to`, being exclusive, the start of the day
 * after the last, so both days chosen are inside the range.
 */
export function dayRange(fromDay: string, toDay: string, timeZone: string): { from?: string; to?: string } {
  return {
    from: DAY.test(fromDay) ? startOfDay(fromDay, timeZone) : undefined,
    to: DAY.test(toDay) ? startOfDay(nextDay(toDay), timeZone) : undefined,
  };
}
