import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import type { ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import ConsoleAgentIdentitiesPage from '@/app/(console)/console/agent-identities/page';
import { AgentIdentitiesScreen } from '@/components/console/AgentIdentitiesScreen';
import { PermissionsProvider } from '@/shared/navigation/require-permission';
import { installAdapter, queryWrapper, resetApiForTests, type Answer, type Sent } from '@/shared/testing/api-adapter';

// Agent identities (SPEC 4.2, ID-10 as amended, AGT-01): the list bound to its agent,
// registering a Google or Entra ID identity behind a fresh sign-in, revoking one, and the
// rule that decides this screen: no secret exists, so none is ever shown.

const ME_PATH = '/api/v1/me';
const PRINCIPALS_PATH = '/api/v1/agent-principals';
const DEFINITIONS_PATH = '/api/v1/agent-definitions';

const definitions = {
  items: [
    { id: 'ag2', key: 'proposal-confirmer', description: 'Confirms a proposal another agent made.', currentVersion: 2, active: true },
    { id: 'ag1', key: 'watch-sweeper', description: 'Sweeps the watched sources.', currentVersion: 1, active: true },
  ],
  total: 2,
};

const NOW = new Date('2026-09-19T08:00:00Z');

const sweeper = {
  id: 'p1',
  kind: 'agent',
  name: 'Watch sweeper, production',
  issuer: 'google',
  subject: 'watch-sweeper@seb-compliance.iam.gserviceaccount.com',
  scopes: ['agent-runs:write', 'sources:write'],
  agent: 'watch-sweeper',
  createdAt: '2026-09-10T08:00:00Z',
  createdBy: { id: 'u11', name: 'Per Ström' },
  lastUsedAt: '2026-09-19T06:02:00Z',
  revokedAt: null,
};

const revoked = { ...sweeper, id: 'p2', name: 'Old sweeper', issuer: 'entra', subject: '5f0c2b9e-1d3a-4c8e-9b7f-2a6d4e8c1f00', createdBy: null, revokedAt: '2026-09-12T09:00:00Z', lastUsedAt: null };

const admin = {
  user: { id: 'u11', email: 'per.strom@seb.test', name: 'Per Ström', locale: 'en' },
  organisation: { id: 'o1', name: 'SEB', timezone: 'Europe/Stockholm' },
  roles: ['admin'],
  permissions: ['agents.manage', 'agent_definitions.manage'],
  platformRoles: ['platform_admin'],
  stepUpValidUntil: null,
};

function server(list: Answer, extra: (sent: Sent) => Answer | undefined = () => undefined): Sent[] {
  return installAdapter((sent) => {
    if (sent.path === ME_PATH) return { status: 200, data: admin };
    const answer = extra(sent);
    if (answer !== undefined) return answer;
    if (sent.path === PRINCIPALS_PATH && sent.method === 'get') return list;
    if (sent.path === DEFINITIONS_PATH && sent.method === 'get') return { status: 200, data: definitions };
    return { status: 403, data: { code: 'forbidden', detail: 'Not for this test.' } };
  });
}

function renderIn(node: ReactNode) {
  const { wrapper: Query } = queryWrapper();
  return render(<Query>{node}</Query>);
}

const rowOf = (id: string) => document.querySelector(`[data-principal-id="${id}"]`) as HTMLElement;
const writes = (sent: Sent[]) => sent.filter((s) => s.method === 'post');

async function openForm(): Promise<HTMLElement> {
  fireEvent.click(await screen.findByRole('button', { name: 'Register an identity' }));
  return screen.findByRole('dialog', { name: 'Register an agent identity' });
}

async function fillAndSubmit(): Promise<HTMLElement> {
  const form = await openForm();
  fireEvent.change(within(form).getByLabelText('Name'), { target: { value: 'Watch sweeper, production' } });
  fireEvent.change(within(form).getByLabelText('Service account email'), { target: { value: 'watch-sweeper@seb-compliance.iam.gserviceaccount.com' } });
  await within(form).findByRole('option', { name: 'watch-sweeper v1' });
  fireEvent.change(within(form).getByLabelText('Agent'), { target: { value: 'ag1' } });
  fireEvent.click(within(form).getByLabelText('agent runs write'));
  fireEvent.click(within(form).getByRole('button', { name: 'Register' }));
  return form;
}

describe('console agent identities', () => {
  beforeEach(() => {
    resetApiForTests();
    vi.useFakeTimers({ shouldAdvanceTime: true });
    vi.setSystemTime(NOW);
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it('lists the identities past the first hundred, reading every page', async () => {
    const page = (offset: number) => Array.from({ length: offset === 0 ? 100 : 1 }, (_, i) => ({ ...sweeper, id: `p${offset + i}`, name: `Identity ${offset + i}` }));
    const sent = installAdapter((s) => {
      if (s.path === ME_PATH) return { status: 200, data: admin };
      if (s.path === PRINCIPALS_PATH) return { status: 200, data: { items: page((s.params as { offset: number }).offset), total: 101 } };
      return { status: 200, data: definitions };
    });
    renderIn(<AgentIdentitiesScreen />);
    expect(await screen.findByText('Identity 100')).toBeInTheDocument();
    expect(sent.filter((s) => s.path === PRINCIPALS_PATH).map((s) => s.params)).toEqual([
      { limit: 100, offset: 0 },
      { limit: 100, offset: 100 },
    ]);
  });

  it('lists each identity with its agent, its issuer, its subject, its scopes and what it is doing now', async () => {
    server({ status: 200, data: { items: [sweeper, revoked], total: 2 } });
    renderIn(<AgentIdentitiesScreen />);
    await screen.findByText(sweeper.name);

    const live = rowOf('p1');
    expect(within(live).getByText('watch-sweeper')).toBeInTheDocument();
    expect(within(live).getByText('Google')).toBeInTheDocument();
    expect(within(live).getByText(sweeper.subject)).toBeInTheDocument();
    expect(within(live).getByText('agent runs write')).toBeInTheDocument();
    expect(within(live).getByText('Active')).toBeInTheDocument();
    expect(live).toHaveTextContent('Registered 10 Sept 2026 by Per Ström');

    // A revoked identity stays listed so the security log has something to point at, and
    // it offers nothing to press.
    const dead = rowOf('p2');
    expect(within(dead).getByText('Revoked')).toBeInTheDocument();
    expect(within(dead).getByText('Entra ID')).toBeInTheDocument();
    expect(dead).toHaveTextContent('Registered 10 Sept 2026 · never used · revoked 12 Sept 2026');
    expect(within(dead).queryByRole('button', { name: 'Revoke' })).toBeNull();
  });

  it('offers the agent from the definitions, every scope the API takes, and asks for an app id under Entra ID', async () => {
    server({ status: 200, data: { items: [], total: 0 } });
    renderIn(<AgentIdentitiesScreen />);
    const form = await openForm();

    const agent = within(form).getByRole('combobox', { name: 'Agent' });
    await within(agent).findByRole('option', { name: 'watch-sweeper v1' });
    expect(within(agent).getAllByRole('option').map((o) => [o.getAttribute('value'), o.textContent])).toEqual([
      ['', 'Choose an agent'],
      ['ag2', 'proposal-confirmer v2'],
      ['ag1', 'watch-sweeper v1'],
    ]);
    expect(within(form).getAllByRole('checkbox').map((box) => box.getAttribute('id'))).toEqual([
      'principal-scope-agent-runs:write',
      'principal-scope-sources:write',
      'principal-scope-changes:write',
      'principal-scope-proposals:write',
      'principal-scope-proposals:review',
      'principal-scope-search:read',
      'principal-scope-library:read',
      'principal-scope-upcoming:read',
      'principal-scope-tenant:read',
    ]);

    fireEvent.change(within(form).getByLabelText('Issued by'), { target: { value: 'entra' } });
    expect(within(form).getByLabelText('Application (client) ID')).toHaveAttribute('type', 'text');
    expect(within(form).queryByLabelText('Service account email')).toBeNull();
  });

  it('asks for every field before it sends anything', async () => {
    const sent = server({ status: 200, data: { items: [], total: 0 } });
    renderIn(<AgentIdentitiesScreen />);
    const form = await openForm();
    const submit = () => fireEvent.click(within(form).getByRole('button', { name: 'Register' }));

    submit();
    expect(await within(form).findByText('Give the identity a name.')).toBeInTheDocument();
    fireEvent.change(within(form).getByLabelText('Name'), { target: { value: 'Sweeper' } });
    submit();
    expect(await within(form).findByText('Enter the identity its tokens carry.')).toBeInTheDocument();
    fireEvent.change(within(form).getByLabelText('Service account email'), { target: { value: 'sweeper@p.iam.gserviceaccount.com' } });
    submit();
    expect(await within(form).findByText('Pick at least one.')).toBeInTheDocument();
    fireEvent.click(within(form).getByLabelText('library read'));
    submit();
    expect(await within(form).findByText('Name the agent this identity runs as.')).toBeInTheDocument();
    expect(writes(sent)).toHaveLength(0);
  });

  it('sends the agent, the issuer, the subject and the scopes, and says the identity is in', async () => {
    const sent = server({ status: 200, data: { items: [], total: 0 } }, (s) => (s.path === PRINCIPALS_PATH && s.method === 'post' ? { status: 201, data: { ...sweeper, scopes: ['agent-runs:write'] } } : undefined));
    renderIn(<AgentIdentitiesScreen />);
    await fillAndSubmit();
    await waitFor(() => expect(writes(sent)).toHaveLength(1));
    expect(writes(sent)[0]?.body).toEqual({
      name: 'Watch sweeper, production',
      issuer: 'google',
      subject: 'watch-sweeper@seb-compliance.iam.gserviceaccount.com',
      scopes: ['agent-runs:write'],
      agentId: 'ag1',
    });
    expect(await screen.findByText('Watch sweeper, production is registered. Its next call gets in.')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('renders a refusal in place, from its code', async () => {
    server({ status: 200, data: { items: [], total: 0 } }, (s) =>
      s.path === PRINCIPALS_PATH && s.method === 'post' ? { status: 409, data: { code: 'duplicate_key', detail: 'That identity is already registered.' } } : undefined,
    );
    renderIn(<AgentIdentitiesScreen />);
    const form = await fillAndSubmit();
    const alert = await within(form).findByRole('alert');
    expect(alert).toHaveAttribute('data-problem-code', 'duplicate_key');
    expect(alert).toHaveTextContent('That identity is already registered. Revoke it where it is, or use another.');
  });

  it('explains in words why an identity of a library team agent is not theirs to register or revoke, naming no permission', async () => {
    const theirs = { status: 403, data: { code: 'permission_denied', detail: 'Only the library team manages the identities of its agents.', requiredPermission: 'agent_definitions.manage' } };
    server({ status: 200, data: { items: [sweeper], total: 1 } }, (s) => (s.method === 'post' ? theirs : undefined));
    renderIn(<AgentIdentitiesScreen />);
    const form = await fillAndSubmit();
    const alert = await within(form).findByRole('alert');
    expect(alert).toHaveTextContent('This agent is run by the library team, and only the people who look after the library team’s agents register or revoke its identities. Ask one of them to do this.');
    expect(alert).not.toHaveTextContent(/agent.definitions/i);
    fireEvent.click(within(form).getByRole('button', { name: 'Cancel' }));

    fireEvent.click(within(rowOf('p1')).getByRole('button', { name: 'Revoke' }));
    const dialog = await screen.findByRole('dialog', { name: `Revoke ${sweeper.name}?` });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke identity' }));
    const refused = await within(dialog).findByRole('alert');
    expect(refused).toHaveTextContent('This agent is run by the library team, and only the people who look after the library team’s agents register or revoke its identities. Ask one of them to do this.');
    expect(refused).not.toHaveTextContent(/agent.definitions/i);
  });

  it('says nothing changed when the fresh sign-in is not completed', async () => {
    server({ status: 200, data: { items: [], total: 0 } }, (s) =>
      s.path === PRINCIPALS_PATH && s.method === 'post' ? { status: 403, data: { code: 'step_up_required', detail: 'Sign in again.' } } : undefined,
    );
    renderIn(<AgentIdentitiesScreen />);
    await fillAndSubmit();
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveAttribute('data-problem-code', 'step_up_required');
    expect(alert).toHaveTextContent('The action was not confirmed, so nothing changed.');
  });

  it('asks before revoking, and revokes through the real route', async () => {
    const sent = server({ status: 200, data: { items: [sweeper], total: 1 } }, (s) => (s.method === 'post' ? { status: 200, data: { ...sweeper, revokedAt: NOW.toISOString() } } : undefined));
    renderIn(<AgentIdentitiesScreen />);
    await screen.findByText(sweeper.name);

    fireEvent.click(within(rowOf('p1')).getByRole('button', { name: 'Revoke' }));
    const dialog = await screen.findByRole('dialog', { name: `Revoke ${sweeper.name}?` });
    expect(dialog).toHaveTextContent('Its next call is refused, for good.');
    // The agent route revokes without a fresh sign-in, so the dialog does not warn of one.
    expect(dialog).not.toHaveTextContent('Revoking asks you to sign in again.');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke identity' }));

    await waitFor(() => expect(writes(sent)).toHaveLength(1));
    expect(writes(sent)[0]?.path).toBe('/api/v1/agent-principals/p1/revoke');
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('keeps the identity when the person thinks again', async () => {
    const sent = server({ status: 200, data: { items: [sweeper], total: 1 } });
    renderIn(<AgentIdentitiesScreen />);
    await screen.findByText(sweeper.name);
    fireEvent.click(within(rowOf('p1')).getByRole('button', { name: 'Revoke' }));
    fireEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Keep it' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(writes(sent)).toHaveLength(0);
  });

  it('says there are no identities yet when the list is empty', async () => {
    server({ status: 200, data: { items: [], total: 0 } });
    renderIn(<AgentIdentitiesScreen />);
    expect(await screen.findByText('No agent identities')).toBeInTheDocument();
  });

  it('offers a retry when the list could not be read', async () => {
    server({ status: 500, data: { code: 'server_error', detail: 'Broken.' } });
    renderIn(<AgentIdentitiesScreen />);
    expect(await screen.findByText('Could not load the agent identities')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument();
  });

  it('shows the Restricted screen, naming the grant, to a session without agents.manage', async () => {
    server({ status: 200, data: { items: [], total: 0 } });
    renderIn(
      <PermissionsProvider permissions={['agent_definitions.manage']}>
        <ConsoleAgentIdentitiesPage />
      </PermissionsProvider>,
    );
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Needs agents manage');
    expect(screen.queryByRole('button', { name: 'Register an identity' })).toBeNull();
  });
});
