import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { AuditLogScreen } from '@/components/admin/AuditLogScreen';
import type { AuditEvent } from '@/features/governance/types';
import { installAdapter, resetApiForTests, type Sent } from '@/shared/testing/api-adapter';
import { renderWith } from '@/shared/testing/render';

// The audit log's filter (AUD-01) offers the record kinds this API writes,
// each by name, and a row wears its kind's name.

const me = {
  user: { id: 'u1', email: 'astrid@seb.example', name: 'Astrid Lund', locale: 'en' },
  organisation: { id: 'o1', name: 'SEB', timezone: 'Europe/Stockholm' },
  roles: [],
  permissions: ['audit.read'],
  platformRoles: [],
};

const EVENT: AuditEvent = {
  id: 'a1',
  createdAt: '2026-12-01T08:00:00Z',
  actor: { type: 'user', id: 'u2', label: 'Karin Berg' },
  action: 'machine_principal.registered',
  subjectType: 'machine_principal',
  subjectId: 'p1',
  subjectTitle: 'watch-sweeper',
  summary: 'An identity was registered.',
  before: {},
  after: {},
  steppedUp: true,
};

let sent: Sent[];

beforeEach(() => {
  resetApiForTests();
  sent = installAdapter((call) => (call.path === '/api/v1/audit-events' ? { status: 200, data: { items: [EVENT], total: 1 } } : { status: 404, data: { code: 'not_found', detail: '' } }), { me });
});

describe('the audit log', () => {
  it('offers the record kinds of this edition by name, and none the API never writes', async () => {
    renderWith(<AuditLogScreen />);
    const filter = screen.getByLabelText('Record kind');
    const offered = within(filter).getAllByRole('option').map((option) => (option as HTMLOptionElement).value);
    expect(offered).toEqual(expect.arrayContaining(['', 'machine_principal', 'agent_run', 'source_fetch', 'calendar_feed', 'feedback', 'export_job', 'org_unit', 'product', 'licence', 'register_entry', 'research_request']));
    for (const gone of ['api_key', 'auth_challenge', 'invitation', 'step_up_assertion', 'support_access', 'webauthn_credential']) expect(offered).not.toContain(gone);
    expect(within(filter).getByRole('option', { name: 'Agent identity' })).toHaveValue('machine_principal');
    expect(within(filter).getByRole('option', { name: 'Any kind of record' })).toHaveValue('');
    // The row's kind is the same name.
    const row = (await screen.findByText('watch-sweeper')).closest('[data-audit-row]') as HTMLElement;
    expect(within(row).getByText('Agent identity')).toBeInTheDocument();
  });

  it('asks the API for the chosen kind by its key, from the first page', async () => {
    renderWith(<AuditLogScreen />);
    await screen.findByText('watch-sweeper');
    fireEvent.change(screen.getByLabelText('Record kind'), { target: { value: 'machine_principal' } });
    await waitFor(() => expect(sent.filter((call) => call.path === '/api/v1/audit-events').at(-1)?.params).toMatchObject({ subjectType: 'machine_principal', offset: 0 }));
  });

  it('names the kinds in Swedish on a Swedish screen', () => {
    renderWith(<AuditLogScreen />, { locale: 'sv' });
    expect(screen.getByRole('option', { name: 'Agentidentitet' })).toHaveValue('machine_principal');
  });
});
