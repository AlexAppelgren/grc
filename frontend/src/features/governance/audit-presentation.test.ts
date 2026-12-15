import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

import { describe, expect, it } from 'vitest';

import { createT, t } from '@/shared/i18n';
import { catalogs } from '@/shared/i18n/messages';

import { actionLabel, AUDIT_SUBJECT_TYPES, dayRange, diffRows, presentAuditEvent, snapshotValue, subjectTypeLabel, subjectTypeOptions } from './audit-presentation';

// The log is a ledger: the kind is one of the kinds the API writes, named in
// the reader's language, the action is the row's own key opened up, the diff
// is the snapshot's values as data, and the day range means the
// organisation's days, not UTC's.

const translate = (key: Parameters<typeof t>[0], vars?: Parameters<typeof t>[1]) => t(key, vars);

// --- The kinds the API writes, read from its code -------------------------
//
// Every audit row is written through `new AuditEntry(action, subjectType, …)`
// (backend-dotnet Platform/Audit/Auditor.cs). The second argument is a string
// in place, a constant of a class, or a value a helper was handed.

const API = join(import.meta.dirname, '..', '..', '..', '..', 'backend-dotnet', 'src', 'ComplianceWatch.Api');

function sources(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const path = join(dir, entry.name);
    // The journeys' seed writes rows named after tables; no deployed log holds them.
    if (entry.isDirectory()) return entry.name === 'Seed' ? [] : sources(path);
    return entry.name.endsWith('.cs') ? [path] : [];
  });
}

/** The arguments of the call whose opening bracket ends at `from`, split at the top level, over as many lines as it takes. */
function argumentsAt(text: string, from: number): string[] {
  const args: string[] = [];
  let current = '';
  let depth = 1;
  let inString = false;
  for (let i = from; depth > 0 && i < text.length; i += 1) {
    const c = text[i]!;
    if (inString) {
      current += c;
      if (c === '\\') current += text[(i += 1)] ?? '';
      else if (c === '"') inString = false;
    } else if (c === '"') {
      inString = true;
      current += c;
    } else if ('([{'.includes(c)) {
      depth += 1;
      current += c;
    } else if (')]}'.includes(c)) {
      depth -= 1;
      if (depth > 0) current += c;
    } else if (c === ',' && depth === 1) {
      args.push(current.trim());
      current = '';
    } else current += c;
  }
  return [...args, current.trim()];
}

const LITERAL = /^"([a-z_]+)"$/;

const CONSTANT = /const string (\w+) = "([a-z_]+)";/g;

/** The subject types written in place or through a constant, and the expressions that only a caller can resolve. */
function writtenKinds(): { kinds: Set<string>; handedIn: Set<string> } {
  const files = sources(API).map((path) => readFileSync(path, 'utf8'));
  // A constant read from another class is written `Class.Name`: the class is the one declared last before it.
  const ofClass = new Map<string, string>();
  for (const text of files) {
    for (const m of text.matchAll(CONSTANT)) {
      const owner = [...text.slice(0, m.index).matchAll(/\b(?:class|record)\s+(\w+)/g)].at(-1)?.[1];
      ofClass.set(`${owner}.${m[1]}`, m[2]!);
    }
  }
  const kinds = new Set<string>();
  const handedIn = new Set<string>();
  for (const text of files) {
    const ofFile = new Map([...text.matchAll(CONSTANT)].map((m) => [m[1]!, m[2]!]));
    for (const m of text.matchAll(/(?<!record )\bAuditEntry\(/g)) {
      const subject = argumentsAt(text, m.index + m[0].length)[1] ?? '';
      const kind = LITERAL.exec(subject)?.[1] ?? ofFile.get(subject) ?? ofClass.get(subject);
      if (kind === undefined) handedIn.add(subject);
      else kinds.add(kind);
    }
  }
  return { kinds, handedIn };
}

// What the helpers are handed that no call names in place, each read from its callers:
// `Audit(…)` in Proposals/Apply.cs (instrument, provision, recurring_duty), and the tagging
// routes, which file a tag on a regulatory change under `change` (Taxonomy/TaggingLogic.cs).
// Every other value a helper is handed is also written in place somewhere.
const HANDED_IN_ONLY = ['change', 'instrument', 'provision', 'recurring_duty'];

describe('audit presentation', () => {
  it('offers exactly the record kinds the API writes an audit row under', () => {
    const { kinds, handedIn } = writtenKinds();
    // A new expression here is a new helper: read its callers, then add what they hand in above.
    expect([...handedIn].sort()).toEqual(['body.SubjectType', 'comment.SubjectType', 'subjectType', 'target.AuditType']);
    expect([...AUDIT_SUBJECT_TYPES].sort()).toEqual([...kinds, ...HANDED_IN_ONLY].sort());
    expect(new Set(AUDIT_SUBJECT_TYPES).size).toBe(AUDIT_SUBJECT_TYPES.length);
    // What the other edition wrote and this API never does.
    for (const gone of ['api_key', 'auth_challenge', 'invitation', 'step_up_assertion', 'support_access', 'webauthn_credential']) {
      expect(AUDIT_SUBJECT_TYPES).not.toContain(gone);
    }
  });

  it('names every kind in every language, and no two alike', () => {
    for (const locale of ['en', 'sv'] as const) {
      const labels = AUDIT_SUBJECT_TYPES.map((kind) => {
        expect(Object.hasOwn(catalogs[locale], `admin.auditLog.subjectType.${kind}`), `${locale}: ${kind}`).toBe(true);
        return subjectTypeLabel(kind, createT(locale));
      });
      expect(new Set(labels).size).toBe(labels.length);
    }
    expect(subjectTypeLabel('machine_principal', createT('en'))).toBe('Agent identity');
    expect(subjectTypeLabel('machine_principal', createT('sv'))).toBe('Agentidentitet');
    expect(subjectTypeLabel('change_case', translate)).toBe('Case');
  });

  it('reads a kind the catalogs do not name yet from its key, and an action from its key', () => {
    expect(subjectTypeLabel('retention_run', translate)).toBe('retention run');
    expect(subjectTypeLabel('toString', translate)).toBe('toString');
    expect(actionLabel('machine_principal.registered')).toBe('machine principal registered');
  });

  it('lists the filter choices by name in the reader\'s language', () => {
    const en = subjectTypeOptions(createT('en'), 'en');
    expect(en).toHaveLength(AUDIT_SUBJECT_TYPES.length);
    expect(en.map((o) => o.label)).toEqual([...en.map((o) => o.label)].sort((a, b) => a.localeCompare(b, 'en')));
    expect(en).toContainEqual({ value: 'source_fetch', label: 'Page fetched for an agent' });
    const sv = subjectTypeOptions(createT('sv'), 'sv');
    expect(sv).toContainEqual({ value: 'change_case', label: 'Ärende' });
    // Swedish sorts Å, Ä and Ö after Z.
    expect(sv.findIndex((o) => o.value === 'change_case')).toBeGreaterThan(sv.findIndex((o) => o.value === 'watched_market'));
  });

  it('pills the record kind as a neutral fact and marks a completed step-up', () => {
    expect(presentAuditEvent({ subjectType: 'membership', steppedUp: false }, translate)).toEqual([
      { key: 'subject:membership', label: 'Member', tone: 'information', order: 0 },
    ]);
    expect(presentAuditEvent({ subjectType: 'machine_principal', steppedUp: true }, translate)).toEqual([
      { key: 'subject:machine_principal', label: 'Agent identity', tone: 'information', order: 0 },
      { key: 'stepped-up', label: 'Confirmed by signing in again', tone: 'positive', order: 1 },
    ]);
  });

  it('shows a value as data: a string as written, anything else as its JSON, an absent field as nothing', () => {
    expect(snapshotValue('Reader')).toBe('Reader');
    expect(snapshotValue(undefined)).toBeNull();
    expect(snapshotValue(null)).toBe('null');
    expect(snapshotValue(4)).toBe('4');
    expect(snapshotValue(false)).toBe('false');
    expect(snapshotValue(['a', 'b'])).toBe('["a","b"]');
    expect(snapshotValue({ en: 'Custody' })).toBe('{"en":"Custody"}');
  });

  it('diffs only the fields that changed, in field order, either side of the change', () => {
    expect(diffRows({ name: 'Old', scopes: ['a'], keep: 'same' }, { name: 'New', scopes: ['a'], added: 2 })).toEqual([
      { field: 'added', before: null, after: '2' },
      { field: 'keep', before: 'same', after: null },
      { field: 'name', before: 'Old', after: 'New' },
    ]);
    expect(diffRows({}, {})).toEqual([]);
  });

  it('turns a pair of days into the instants the tenant means, with the last day inside the range', () => {
    // Stockholm is two hours ahead in September, so its day starts at 22:00 UTC the evening before.
    expect(dayRange('2026-09-19', '2026-09-19', 'Europe/Stockholm')).toEqual({
      from: '2026-09-18T22:00:00.000Z',
      to: '2026-09-19T22:00:00.000Z',
    });
    // A zone behind UTC starts its day later, never earlier.
    expect(dayRange('2026-09-19', '', 'America/New_York')).toEqual({ from: '2026-09-19T04:00:00.000Z', to: undefined });
    expect(dayRange('', '2026-12-31', 'UTC')).toEqual({ from: undefined, to: '2027-01-01T00:00:00.000Z' });
    expect(dayRange('', '', 'Europe/Stockholm')).toEqual({ from: undefined, to: undefined });
    // A half-typed day is no bound at all, rather than an invalid instant.
    expect(dayRange('2026-09', '20', 'Europe/Stockholm')).toEqual({ from: undefined, to: undefined });
  });
});
