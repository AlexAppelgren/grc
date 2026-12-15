import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { accessEntry, principal } from '@/features/agent-access/AccessScreen.test';
import { EntryScreen } from '@/features/agent-access/EntryScreen';
import { installAdapter, resetApiForTests, type Answer, type Sent } from '@/shared/testing/api-adapter';
import { renderWith } from '@/shared/testing/render';

// One entry (ACC-01, ACC-02, ACC-03, ACC-08, J-11): what it reads, its own
// half of tenant reach, its Google or Entra ID identities registered and
// revoked with nothing secret shown, revoking the entry for good, the access
// log paged, and Not found for another organisation's.

const V1 = '/api/v1';
const ENTRY = `${V1}/agent-access/e1`;
const CALLS = `${ENTRY}/calls`;
const REACH = `${V1}/tenant/reach`;
const ADMIN = ['agent_access.manage', 'security.manage'];
const PRINCIPALS = `${ENTRY}/principals`;

const call = (id: string, extra: Record<string, unknown> = {}) => ({
  id,
  at: '2026-09-25T06:41:00Z',
  credential: { id: 'p1', keyPrefix: 'Order router CI', kind: 'service' },
  person: null,
  tool: 'listObligations',
  filters: { jurisdiction: ['se'], binding: [] },
  recordCount: 11,
  scopes: ['library:read'],
  scope: { narrowed: true, terms: { product_type: ['derivatives', 'securities'] } },
  durationMs: 412,
  status: 200,
  ...extra,
});

interface World {
  entry: Record<string, unknown>;
  orgReach: boolean;
  calls: unknown[];
  total: number;
}

function server(world: Partial<World> = {}, extra: (sent: Sent) => Answer | undefined = () => undefined): Sent[] {
  const w: World = { entry: accessEntry(), orgReach: true, calls: [call('c1')], total: 1, ...world };
  return installAdapter((sent) => {
    const answer = extra(sent);
    if (answer !== undefined) return answer;
    if (sent.method !== 'get') return { status: 500 };
    if (sent.path === ENTRY) return { status: 200, data: w.entry };
    if (sent.path === CALLS) return { status: 200, data: { items: w.calls, total: w.total } };
    if (sent.path === REACH) return { status: 200, data: { enabled: w.orgReach, changedAt: null, changedBy: null, pending: null } };
    return { status: 404, data: { code: 'not_found', detail: 'Not for this test.' } };
  });
}

function open(permissions: readonly string[] = ADMIN) {
  return renderWith(<EntryScreen entryId="e1" />, { permissions });
}

/** The element once it renders; waitFor retries until the query finds it. */
const found = (selector: string): Promise<HTMLElement> =>
  waitFor(() => {
    const element = document.querySelector<HTMLElement>(selector);
    expect(element).not.toBeNull();
    return element as HTMLElement;
  });
const writes = (sent: Sent[]) => sent.filter((s) => s.method !== 'get').map((s) => ({ method: s.method, path: s.path, body: s.body }));
const problem = (code: string, status = 422): Answer => ({ status, data: { code, detail: 'Server words the screen never shows.' } });

describe('agent access entry page', () => {
  beforeEach(() => resetApiForTests());

  it('shows what the entry reads, who registered it and its identities with their issuer and subject', async () => {
    server();
    open();
    expect(await screen.findByRole('heading', { name: 'Trading platform coding agent' })).toBeInTheDocument();
    expect(screen.getAllByText(/^Registered .* by Erik Holm$/).length).toBeGreaterThan(0);
    const live = document.querySelector('[data-principal-id="p1"]') as HTMLElement;
    expect(within(live).getByText('Entra ID')).toHaveAttribute('data-pill', 'information');
    expect(within(live).getByText('5f0c2b9e-1d3a-4c8e-9b7f-2a6d4e8c1f00')).toBeInTheDocument();
    expect(within(live).getByText('library read')).toHaveAttribute('data-pill', 'information');
    expect(within(live).getByRole('button', { name: 'Revoke' })).toBeInTheDocument();
    const revoked = document.querySelector('[data-principal-id="p2"]') as HTMLElement;
    expect(within(revoked).getByText('Revoked')).toHaveAttribute('data-pill', 'warning');
    expect(within(revoked).queryByRole('button', { name: 'Revoke' })).toBeNull();
  });

  it('switches the entry’s own reach with its version, and disables it with the reason while the organisation switch is off', async () => {
    const sent = server({}, (s) => (s.method === 'put' ? { status: 200, data: accessEntry({ tenantReach: false, version: 4 }) } : undefined));
    const { unmount } = open();
    const toggle = await screen.findByLabelText(/^Reads our register decisions/);
    await waitFor(() => expect(toggle).toBeEnabled());
    fireEvent.click(toggle);
    await waitFor(() => expect(writes(sent)).toEqual([{ method: 'put', path: `${ENTRY}/tenant-reach`, body: { enabled: false } }]));
    unmount();

    resetApiForTests();
    server({ orgReach: false });
    open();
    const off = await screen.findByText(/Our register stays inside Compliance Watch until two people/);
    expect(within(off).getByRole('link', { name: 'Go to Security' })).toHaveAttribute('href', '/admin/security');
    expect(screen.getByLabelText(/^Reads our register decisions/)).toBeDisabled();
  });

  it('registers an identity with the read scopes chosen, refuses one without a scope, and shows nothing secret', async () => {
    const created = principal({ id: 'p9', name: 'Nightly', scopes: ['search:read'] });
    const sent = server({}, (s) => (s.method === 'post' && s.path === PRINCIPALS ? { status: 201, data: created } : undefined));
    open();
    fireEvent.click(await screen.findByRole('button', { name: 'Register an identity' }));
    const dialog = await screen.findByRole('dialog', { name: 'Register an identity for Trading platform coding agent' });
    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: 'Nightly' } });
    fireEvent.change(within(dialog).getByLabelText('Service account email'), { target: { value: 'nightly@trading-ci.iam.gserviceaccount.com' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Register' }));
    expect(await within(dialog).findByText('Pick at least one.')).toBeInTheDocument();
    // An entry reads and nothing else: no scope that writes is offered.
    expect(within(dialog).getAllByRole('checkbox').map((box) => box.getAttribute('id'))).toEqual([
      'principal-scope-library:read',
      'principal-scope-search:read',
      'principal-scope-upcoming:read',
      'principal-scope-tenant:read',
    ]);

    fireEvent.click(within(dialog).getByLabelText(/^search read/));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Register' }));
    expect(await screen.findByText('Nightly is registered. Its next call gets in.')).toBeInTheDocument();
    expect(writes(sent)).toEqual([
      { method: 'post', path: PRINCIPALS, body: { name: 'Nightly', issuer: 'google', subject: 'nightly@trading-ci.iam.gserviceaccount.com', scopes: ['search:read'] } },
    ]);
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(document.querySelector('[data-new-key]')).toBeNull();
  });

  it('registers an Entra ID application by its app id, and renders a refusal from its code', async () => {
    const sent = server({}, (s) => (s.method === 'post' && s.path === PRINCIPALS ? problem('duplicate_key', 409) : undefined));
    open();
    fireEvent.click(await screen.findByRole('button', { name: 'Register an identity' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: 'Nightly' } });
    fireEvent.change(within(dialog).getByLabelText('Issued by'), { target: { value: 'entra' } });
    fireEvent.change(within(dialog).getByLabelText('Application (client) ID'), { target: { value: ' 0e7a1c44-9f2d-4b8a-8c11-6d3e5f7a9b20 ' } });
    fireEvent.click(within(dialog).getByLabelText(/^library read/));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Register' }));
    expect(await within(dialog).findByText('That identity is already registered. Revoke it where it is, or use another.')).toBeInTheDocument();
    expect(writes(sent)[0]?.body).toEqual({ name: 'Nightly', issuer: 'entra', subject: '0e7a1c44-9f2d-4b8a-8c11-6d3e5f7a9b20', scopes: ['library:read'] });
  });

  it('revokes one identity after a confirmation', async () => {
    const sent = server({}, (s) => (s.method === 'post' && s.path === `${PRINCIPALS}/p1/revoke` ? { status: 200, data: principal({ revokedAt: '2026-09-25T09:00:00Z' }) } : undefined));
    open();
    const live = await found('[data-principal-id="p1"]');
    fireEvent.click(within(live).getByRole('button', { name: 'Revoke' }));
    const dialog = await screen.findByRole('dialog', { name: 'Revoke Order router CI?' });
    expect(dialog).toHaveTextContent('Revoking asks you to sign in again.');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke identity' }));
    await waitFor(() => expect(writes(sent)).toEqual([{ method: 'post', path: `${PRINCIPALS}/p1/revoke`, body: {} }]));
  });

  it('revokes the entry after a confirmation and leaves it read-only', async () => {
    let revoked = false;
    const gone = accessEntry({ active: false, revokedAt: '2026-09-25T09:00:00Z', revokedBy: { id: 'u-erik', name: 'Erik Holm' }, version: 4 });
    const sent = server({}, (s) => {
      if (s.method === 'post' && s.path === `${ENTRY}/revoke`) {
        revoked = true;
        return { status: 200, data: gone };
      }
      return s.method === 'get' && s.path === ENTRY && revoked ? { status: 200, data: gone } : undefined;
    });
    open();
    const head = await screen.findByRole('heading', { name: 'Trading platform coding agent' });
    fireEvent.click(within(head.parentElement?.parentElement as HTMLElement).getByRole('button', { name: 'Revoke' }));
    const dialog = await screen.findByRole('dialog', { name: 'Revoke Trading platform coding agent?' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke the agent' }));
    expect(await screen.findByText('Revoked. Its identities stopped working.')).toBeInTheDocument();
    expect(writes(sent)).toEqual([{ method: 'post', path: `${ENTRY}/revoke`, body: {} }]);
    expect(screen.queryByRole('button', { name: 'Edit' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Register an identity' })).toBeNull();
    expect(screen.getByLabelText(/^Reads our register decisions/)).toBeDisabled();
  });

  it('renders a stale edit in place with a way to load the latest', async () => {
    const sent = server({}, (s) => (s.method === 'patch' ? problem('stale_write', 409) : undefined));
    open();
    fireEvent.click(await screen.findByRole('button', { name: 'Edit' }));
    const dialog = await screen.findByRole('dialog', { name: 'Edit Trading platform coding agent' });
    expect(within(dialog).getByLabelText('Name')).toHaveValue('Trading platform coding agent');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(await within(dialog).findByText(/Someone else changed this agent while you were editing/)).toBeInTheDocument();
    const reads = sent.filter((s) => s.method === 'get' && s.path === ENTRY).length;
    fireEvent.click(within(dialog).getByRole('button', { name: 'Load the latest' }));
    await waitFor(() => expect(sent.filter((s) => s.method === 'get' && s.path === ENTRY).length).toBe(reads + 1));
  });

  it('reads the access log without content and pages it', async () => {
    const sent = server({ calls: [call('c1', { person: { id: 'u-anna', name: 'Anna Berg' }, credential: { id: 'p1', keyPrefix: 'Order router CI', kind: 'personal' } })], total: 45 });
    open();
    const row = await found('[data-call-id="c1"]');
    expect(within(row).getByText('Order router CI')).toBeInTheDocument();
    expect(within(row).getAllByText('List obligations').length).toBeGreaterThan(0);
    expect(within(row).getByText('Jurisdiction, Binding')).toBeInTheDocument();
    expect(within(row).getByText('Anna Berg')).toBeInTheDocument();
    expect(within(row).getByText('2 terms')).toBeInTheDocument();
    expect(within(row).getByText('412 ms')).toBeInTheDocument();
    expect(screen.getByText('1 to 1 of 45')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Newer' })).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: 'Older' }));
    await waitFor(() => expect(sent.filter((s) => s.path === CALLS).map((s) => s.params)).toEqual([{ limit: 20, offset: 0 }, { limit: 20, offset: 20 }]));
  });

  it('says when the agent has made no call yet', async () => {
    server({ calls: [], total: 0 });
    open();
    expect(await screen.findByText('No calls yet')).toBeInTheDocument();
  });

  it('renders a refused reach change from its code', async () => {
    server({}, (s) => (s.method === 'put' ? problem('invalid_transition', 409) : undefined));
    open();
    const toggle = await screen.findByLabelText(/^Reads our register decisions/);
    await waitFor(() => expect(toggle).toBeEnabled());
    fireEvent.click(toggle);
    const panel = await found('[data-entry-reach]');
    expect(await within(panel).findByText('This agent is revoked, so it cannot change.')).toBeInTheDocument();
    expect(screen.queryByText('Server words the screen never shows.')).toBeNull();
  });

  it('keeps the entry when Revoke is dismissed, and renders a refused revoke from its code', async () => {
    const sent = server({}, (s) => (s.method === 'post' && s.path === `${ENTRY}/revoke` ? problem('stale_write', 409) : undefined));
    open();
    const head = await screen.findByRole('heading', { name: 'Trading platform coding agent' });
    const actions = head.parentElement?.parentElement as HTMLElement;
    fireEvent.click(within(actions).getByRole('button', { name: 'Revoke' }));
    let dialog = await screen.findByRole('dialog', { name: 'Revoke Trading platform coding agent?' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Keep it' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    fireEvent.click(within(actions).getByRole('button', { name: 'Revoke' }));
    dialog = await screen.findByRole('dialog', { name: 'Revoke Trading platform coding agent?' });
    fireEvent.keyDown(dialog, { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(writes(sent)).toEqual([]);

    fireEvent.click(within(actions).getByRole('button', { name: 'Revoke' }));
    dialog = await screen.findByRole('dialog', { name: 'Revoke Trading platform coding agent?' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke the agent' }));
    expect(await within(dialog).findByText('Someone else changed this agent first. Nothing was saved.')).toBeInTheDocument();
    expect(screen.queryByText('Revoked. Its identities stopped working.')).toBeNull();
  });

  it('dates a revoked entry nobody is named for from when it was registered, with nothing left to register or revoke', async () => {
    server({ entry: accessEntry({ active: false, revokedAt: null, revokedBy: null }) });
    open();
    const note = await found('[data-entry-revoked]');
    expect(note.textContent).toMatch(/^Revoked .*2026/);
    expect(note.textContent).not.toContain(' by ');
    expect(note).toHaveTextContent('Its identities stopped working. The entry and its access log stay, read-only.');
    expect(screen.queryByRole('button', { name: 'Revoke' })).toBeNull();
    expect(screen.queryByText('Changing it asks you to sign in again.')).toBeNull();
  });

  it('names who revoked an entry that carries no revocation date', async () => {
    server({ entry: accessEntry({ active: false, revokedAt: null, revokedBy: { id: 'u-erik', name: 'Erik Holm' } }) });
    open();
    const note = await found('[data-entry-revoked]');
    expect(note.textContent).toMatch(/^Revoked .*2026.* by Erik Holm /);
  });

  it('says so when the entry cannot load, and tries again', async () => {
    let failed = false;
    const sent = server({}, (s) => {
      if (s.path !== ENTRY || failed) return undefined;
      failed = true;
      return { status: 500 };
    });
    open();
    expect(await screen.findByText('Could not load this agent')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Trading platform coding agent' })).toBeInTheDocument();
    expect(sent.filter((s) => s.method === 'get' && s.path === ENTRY)).toHaveLength(2);
  });

  it('saves an edit with its version and closes, and Cancel closes without sending', async () => {
    const sent = server({}, (s) => (s.method === 'patch' ? { status: 200, data: accessEntry({ name: 'Order router agent', version: 4 }) } : undefined));
    open();
    fireEvent.click(await screen.findByRole('button', { name: 'Edit' }));
    let dialog = await screen.findByRole('dialog', { name: 'Edit Trading platform coding agent' });
    expect(within(dialog).getByText('A change applies to its next call.')).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(writes(sent)).toEqual([]);

    fireEvent.click(screen.getByRole('button', { name: 'Edit' }));
    dialog = await screen.findByRole('dialog', { name: 'Edit Trading platform coding agent' });
    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: 'Order router agent' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(writes(sent)).toEqual([
      { method: 'patch', path: ENTRY, body: { name: 'Order router agent', purpose: 'Designs and reviews the order-routing service.', ownerTeam: 'trading', departmentIds: ['d-trading'], productIds: ['p-deriv'] } },
    ]);
    expect(await screen.findByRole('heading', { name: 'Order router agent' })).toBeInTheDocument();
  });

  it('refuses a registration without a name or a subject, lets a chosen scope go again, and closes on Cancel or Escape without sending', async () => {
    const sent = server();
    open();
    fireEvent.click(await screen.findByRole('button', { name: 'Register an identity' }));
    let dialog = await screen.findByRole('dialog', { name: 'Register an identity for Trading platform coding agent' });
    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: '   ' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Register' }));
    expect(await within(dialog).findByText('Give the identity a name.')).toBeInTheDocument();
    expect(within(dialog).getByLabelText('Name')).toHaveAttribute('aria-invalid', 'true');
    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: 'Nightly' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Register' }));
    expect(await within(dialog).findByText('Enter the identity its tokens carry.')).toBeInTheDocument();
    const library = within(dialog).getByLabelText(/^library read/);
    fireEvent.click(library);
    expect(library).toBeChecked();
    fireEvent.click(library);
    expect(library).not.toBeChecked();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    fireEvent.click(screen.getByRole('button', { name: 'Register an identity' }));
    dialog = await screen.findByRole('dialog', { name: 'Register an identity for Trading platform coding agent' });
    fireEvent.keyDown(dialog, { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(writes(sent)).toEqual([]);
  });

  it('says when there is no identity yet', async () => {
    server({ entry: accessEntry({ principals: [] }) });
    open();
    expect(await screen.findByText('No identities yet. Register the one the agent runs as so it can read.')).toBeInTheDocument();
    expect(document.querySelector('[data-principals-list]')).toBeNull();
  });

  it('keeps an identity when its revoke is dismissed, and renders a refused revoke from its code', async () => {
    const sent = server({}, (s) => (s.method === 'post' && s.path === `${PRINCIPALS}/p1/revoke` ? problem('step_up_required', 403) : undefined));
    open();
    const live = await found('[data-principal-id="p1"]');
    fireEvent.click(within(live).getByRole('button', { name: 'Revoke' }));
    let dialog = await screen.findByRole('dialog', { name: 'Revoke Order router CI?' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Keep it' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    fireEvent.click(within(live).getByRole('button', { name: 'Revoke' }));
    dialog = await screen.findByRole('dialog', { name: 'Revoke Order router CI?' });
    fireEvent.keyDown(dialog, { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(writes(sent)).toEqual([]);

    fireEvent.click(within(live).getByRole('button', { name: 'Revoke' }));
    dialog = await screen.findByRole('dialog', { name: 'Revoke Order router CI?' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Revoke identity' }));
    expect(await within(dialog).findByText('The action was not confirmed, so nothing changed.')).toBeInTheDocument();
  });

  it('names a call with no filter, no count and the whole scope, and pages back to newer calls', async () => {
    const sent = server({ calls: [call('c1', { filters: {}, recordCount: null, scope: { narrowed: false, terms: {} } })], total: 45 });
    open();
    const row = await found('[data-call-id="c1"]');
    expect(within(row).getByText('None')).toBeInTheDocument();
    expect(within(row).getByText('Not counted')).toBeInTheDocument();
    expect(within(row).getByText('Whole scope')).toBeInTheDocument();
    expect(within(row).getByText('—')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Older' }));
    await waitFor(() => expect(screen.getByText('21 to 21 of 45')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Newer' }));
    await waitFor(() => expect(screen.getByText('1 to 1 of 45')).toBeInTheDocument());
    const pages = sent.filter((s) => s.path === CALLS).map((s) => s.params);
    expect(pages.slice(0, 2)).toEqual([
      { limit: 20, offset: 0 },
      { limit: 20, offset: 20 },
    ]);
    expect(pages.at(-1)).toEqual({ limit: 20, offset: 0 });
  });

  it('says so when the access log cannot load, and tries again', async () => {
    let failed = false;
    const sent = server({}, (s) => {
      if (s.path !== CALLS || failed) return undefined;
      failed = true;
      return { status: 500 };
    });
    open();
    expect(await screen.findByText('Could not load the access log')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await found('[data-call-id="c1"]')).toBeInTheDocument();
    expect(sent.filter((s) => s.path === CALLS)).toHaveLength(2);
  });

  it('answers another bank’s entry, or none, with Not found', async () => {
    server({}, (s) => (s.path === ENTRY ? problem('not_found', 404) : undefined));
    open();
    expect(await screen.findByText('There is nothing at this address in your organisation.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Access' })).toHaveAttribute('href', '/admin/agents/access');
  });
});
