import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { AccessScreen } from '@/features/agent-access/AccessScreen';
import { LocaleProvider } from '@/shared/i18n/LocaleProvider';
import { PermissionsProvider } from '@/shared/navigation/require-permission';
import { installAdapter, queryWrapper, resetApiForTests, type Answer, type Sent } from '@/shared/testing/api-adapter';

// The Access tab (ACC-01, ACC-02, ACC-08, J-11): the bank's own agents with
// what each reads now, the organisation's switch named with a link and never
// drawn, and Register with its pickers, its own refusals and a fresh sign-in.

const V1 = '/api/v1';
const ACCESS = `${V1}/agent-access`;
const REACH = `${V1}/tenant/reach`;
const ADMIN = ['agent_access.manage', 'security.manage', 'watch.read'];
const ACCESS_ONLY = ['agent_access.manage', 'watch.read'];

export const principal = (extra: Record<string, unknown> = {}) => ({
  id: 'p1',
  kind: 'agent_access',
  name: 'Order router CI',
  issuer: 'google',
  subject: 'order-router@trading-ci.iam.gserviceaccount.com',
  scopes: ['library:read'],
  agent: null,
  createdAt: '2026-09-12T08:00:00Z',
  createdBy: { id: 'u-erik', name: 'Erik Holm' },
  lastUsedAt: null,
  revokedAt: null,
  ...extra,
});

export const accessEntry = (extra: Record<string, unknown> = {}) => ({
  id: 'e1',
  name: 'Trading platform coding agent',
  purpose: 'Designs and reviews the order-routing service.',
  ownerTeam: { key: 'trading', kind: 'team', label: 'Trading platform team' },
  departments: [{ id: 'd-trading', name: 'Trading' }],
  products: [{ id: 'p-deriv', name: 'Derivatives' }],
  tenantReach: true,
  active: true,
  createdBy: { id: 'u-erik', name: 'Erik Holm' },
  createdAt: '2026-09-12T08:00:00Z',
  revokedAt: null,
  revokedBy: null,
  version: 3,
  principals: [
    principal({ id: 'p1', name: 'Order router CI', issuer: 'entra', subject: '5f0c2b9e-1d3a-4c8e-9b7f-2a6d4e8c1f00', lastUsedAt: '2026-09-25T06:41:00Z' }),
    principal({ id: 'p2', name: 'Order router, old', revokedAt: '2026-09-20T08:00:00Z' }),
  ],
  ...extra,
});

const unit = (id: string, name: string, parentId: string | null = null) => ({ id, kind: 'business_area', name, parentId, orgNumber: '', lei: '', countryCode: 'SE', entityTerm: null, head: null, active: true, version: 1 });
const product = (id: string, name: string, orgUnitId: string, terms: string[]) => ({ id, name, description: '', status: 'live', launchDate: null, orgUnitId, owner: null, terms: terms.map((key) => ({ key, label: key })), version: 1 });

interface World {
  entries: unknown[];
  reach: { enabled: boolean; changedAt: string | null; changedBy: null; pending: null };
}

function server(world: Partial<World> = {}, extra: (sent: Sent) => Answer | undefined = () => undefined): Sent[] {
  const w: World = { entries: [accessEntry()], reach: { enabled: true, changedAt: '2026-09-25T07:40:00Z', changedBy: null, pending: null }, ...world };
  return installAdapter((sent) => {
    const answer = extra(sent);
    if (answer !== undefined) return answer;
    if (sent.method !== 'get') return { status: 500 };
    if (sent.path === ACCESS) return { status: 200, data: { items: w.entries, total: w.entries.length } };
    if (sent.path === REACH) return { status: 200, data: w.reach };
    if (sent.path === `${V1}/vocab/team`) return { status: 200, data: { items: [{ key: 'trading', label: 'Trading platform team' }, { key: 'procurement', label: 'Procurement' }], total: 2 } };
    if (sent.path === `${V1}/tenant/org-units`) return { status: 200, data: { items: [unit('d-trading', 'Trading'), unit('d-proc', 'Procurement')], total: 2 } };
    if (sent.path === `${V1}/tenant/products`) return { status: 200, data: { items: [product('p-deriv', 'Derivatives', 'd-trading', ['derivatives'])], total: 1 } };
    return { status: 404, data: { code: 'not_found', detail: 'Not for this test.' } };
  });
}

function open(permissions: readonly string[] | null, ui = <AccessScreen />) {
  const { wrapper: Query } = queryWrapper();
  return render(
    <Query>
      <PermissionsProvider permissions={permissions}>
        <LocaleProvider locale="en">{ui}</LocaleProvider>
      </PermissionsProvider>
    </Query>,
  );
}

const row = () => document.querySelector('[data-entry-id="e1"]') as HTMLElement;
const problem = (code: string, status = 422): Answer => ({ status, data: { code, detail: 'Server words the screen never shows.' } });

describe('agent access tab', () => {
  beforeEach(() => resetApiForTests());

  it('lists an entry with its state, what it reads now, its scope and its identities', async () => {
    server();
    open(ADMIN);
    await waitFor(() => expect(row()).not.toBeNull());
    expect(within(row()).getByRole('link', { name: 'Trading platform coding agent' })).toHaveAttribute('href', '/admin/agents/access/e1');
    expect(within(row()).getByText('Active')).toHaveAttribute('data-pill', 'positive');
    expect(await within(row()).findByText('Reads our register')).toHaveAttribute('data-pill', 'notice');
    expect(within(row()).getByText('Trading')).toHaveAttribute('data-pill', 'brand');
    expect(within(row()).getByText('Derivatives')).toHaveAttribute('data-pill', 'brand');
    expect(within(row()).getByText('Owned by Trading platform team')).toBeInTheDocument();
    // A revoked identity is not counted, but its last call still is the entry's latest.
    expect(within(row()).getByText(/^1 identity · last used /)).toBeInTheDocument();
    const line = document.querySelector('[data-reach-line="on"]') as HTMLElement;
    expect(within(line).getByRole('link', { name: 'Change it under Security' })).toHaveAttribute('href', '/admin/security');
  });

  it('reads every entry as Library only while the organisation switch is off, and says where to change it', async () => {
    server({ reach: { enabled: false, changedAt: null, changedBy: null, pending: null } });
    open(ADMIN);
    expect(await screen.findByText('Library only')).toHaveAttribute('data-pill', 'information');
    expect(screen.queryByText('Reads our register')).toBeNull();
    const line = document.querySelector('[data-reach-line="off"]') as HTMLElement;
    expect(within(line).getByRole('link', { name: 'Go to Security' })).toHaveAttribute('href', '/admin/security');
    expect(screen.queryByRole('switch')).toBeNull();
  });

  it('never reads tenant reach without security.manage, and draws no reach pill it cannot know', async () => {
    const sent = server();
    open(ACCESS_ONLY);
    await waitFor(() => expect(row()).not.toBeNull());
    expect(document.querySelector('[data-reach-line="unknown"]')).not.toBeNull();
    expect(screen.queryByText('Reads our register')).toBeNull();
    expect(screen.queryByText('Library only')).toBeNull();
    expect(sent.some((s) => s.path === REACH)).toBe(false);
  });

  it('shows a revoked entry with who revoked it and no identity line, and an entry naming nothing as the whole scope', async () => {
    server({ entries: [accessEntry({ active: false, revokedAt: '2026-09-19T09:00:00Z', revokedBy: { id: 'u-erik', name: 'Erik Holm' }, departments: [], products: [] })] });
    open(ADMIN);
    await waitFor(() => expect(row()).not.toBeNull());
    expect(within(row()).getByText('Revoked')).toHaveAttribute('data-pill', 'information');
    expect(within(row()).getByText(/^Revoked .* by Erik Holm$/)).toBeInTheDocument();
    expect(within(row()).getByText('All of our regulatory scope')).toBeInTheDocument();
    expect(within(row()).queryByText('Identities')).toBeNull();
  });

  it('has an empty state', async () => {
    server({ entries: [] });
    open(ADMIN);
    expect(await screen.findByText('No agents registered')).toBeInTheDocument();
  });

  it('lists every entry, past the first page of the route', async () => {
    const entries = Array.from({ length: 130 }, (_, i) => accessEntry({ id: `e${i}`, name: `Agent ${i}`, principals: [] }));
    const sent = server({}, (s) => {
      if (s.method !== 'get' || s.path !== ACCESS) return undefined;
      const { limit, offset } = s.params as { limit: number; offset: number };
      return { status: 200, data: { items: entries.slice(offset, offset + limit), total: entries.length } };
    });
    open(ADMIN);
    expect(await screen.findByText('Agent 129')).toBeInTheDocument();
    expect(screen.getByText('Agent 0')).toBeInTheDocument();
    expect(sent.filter((s) => s.path === ACCESS).map((s) => s.params)).toEqual([
      { limit: 100, offset: 0 },
      { limit: 100, offset: 100 },
    ]);
  });

  it('says so when the list cannot load', async () => {
    server({}, (s) => (s.path === ACCESS ? { status: 500 } : undefined));
    open(ADMIN);
    expect(await screen.findByText('Could not load the agents')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument();
  });

  it('registers an agent with its team, departments and products, and refuses a missing name before sending', async () => {
    const sent = server({}, (s) => (s.method === 'post' && s.path === ACCESS ? { status: 201, data: accessEntry({ id: 'e2' }) } : undefined));
    open(ADMIN);
    fireEvent.click(await screen.findByRole('button', { name: 'Register an agent' }));
    const dialog = await screen.findByRole('dialog', { name: 'Register an agent' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Register' }));
    expect(await within(dialog).findByText('Give it a name.')).toBeInTheDocument();
    expect(sent.some((s) => s.method === 'post' && s.path === ACCESS)).toBe(false);

    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: '  Supplier contract reader ' } });
    fireEvent.change(within(dialog).getByLabelText('Purpose'), { target: { value: 'Reads supplier contracts.' } });
    await within(dialog).findByRole('option', { name: 'Procurement' });
    fireEvent.change(within(dialog).getByLabelText('Owned by'), { target: { value: 'procurement' } });
    fireEvent.click(await within(dialog).findByLabelText(/^Trading/));
    fireEvent.click(within(dialog).getByLabelText('Derivatives'));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Register' }));

    expect(await screen.findByText('Registered. Register the identity it runs as so it can read.')).toBeInTheDocument();
    expect(sent.filter((s) => s.method === 'post' && s.path === ACCESS).map((s) => s.body)).toEqual([
      { name: 'Supplier contract reader', purpose: 'Reads supplier contracts.', ownerTeam: 'procurement', departmentIds: ['d-trading'], productIds: ['p-deriv'] },
    ]);
  });

  it('warns that a department bringing no product would read nothing, and names what each department brings', async () => {
    server();
    open(ADMIN);
    fireEvent.click(await screen.findByRole('button', { name: 'Register an agent' }));
    const dialog = await screen.findByRole('dialog', { name: 'Register an agent' });
    expect(await within(dialog).findByText('No products')).toBeInTheDocument();
    fireEvent.click(within(dialog).getByLabelText(/^Procurement/));
    expect(within(dialog).getByText(/so this agent would read nothing/)).toBeInTheDocument();
    fireEvent.click(within(dialog).getByLabelText('Derivatives'));
    expect(within(dialog).queryByText(/so this agent would read nothing/)).toBeNull();
  });

  it('renders a refusal from its code, never the server’s words', async () => {
    server({}, (s) => (s.method === 'post' ? problem('unknown_key') : undefined));
    open(ADMIN);
    fireEvent.click(await screen.findByRole('button', { name: 'Register an agent' }));
    const dialog = await screen.findByRole('dialog', { name: 'Register an agent' });
    fireEvent.change(within(dialog).getByLabelText('Name'), { target: { value: 'A' } });
    fireEvent.change(within(dialog).getByLabelText('Purpose'), { target: { value: 'B' } });
    await within(dialog).findByRole('option', { name: 'Procurement' });
    fireEvent.change(within(dialog).getByLabelText('Owned by'), { target: { value: 'procurement' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Register' }));
    expect(await within(dialog).findByText('Something you chose is no longer ours to choose. Reload and try again.')).toBeInTheDocument();
    expect(screen.queryByText('Server words the screen never shows.')).toBeNull();
  });

  it('still registers when a picker cannot load, and says the list is missing', async () => {
    server({}, (s) => (s.path === `${V1}/tenant/products` ? problem('not_built', 501) : undefined));
    open(ADMIN);
    fireEvent.click(await screen.findByRole('button', { name: 'Register an agent' }));
    const dialog = await screen.findByRole('dialog', { name: 'Register an agent' });
    expect(await within(dialog).findByText('Could not load this list. You can still save without it.')).toBeInTheDocument();
  });

  it('names what a half-narrowed entry reads, and an entry with no identity as never used', async () => {
    server({
      entries: [
        accessEntry({ products: [], principals: [] }),
        accessEntry({ id: 'e2', name: 'Payments reviewer', departments: [], products: [{ id: 'p-pay', name: 'Payments' }], principals: [] }),
      ],
    });
    open(ADMIN);
    await waitFor(() => expect(row()).not.toBeNull());
    const departmentsOnly = row();
    expect(within(departmentsOnly).getByText('Trading')).toHaveAttribute('data-pill', 'brand');
    expect(within(departmentsOnly).getByText('None named')).toBeInTheDocument();
    expect(within(departmentsOnly).getByText('No identities · never used')).toBeInTheDocument();
    const productsOnly = document.querySelector('[data-entry-id="e2"]') as HTMLElement;
    expect(within(productsOnly).getByText('None named')).toBeInTheDocument();
    expect(within(productsOnly).getByText('Payments')).toHaveAttribute('data-pill', 'brand');
  });

  it('dates a revoked entry without its own date from when it was registered, naming who revoked it when known', async () => {
    server({ entries: [accessEntry({ active: false, revokedAt: null, revokedBy: null }), accessEntry({ id: 'e2', active: false, revokedAt: null, revokedBy: { id: 'u-erik', name: 'Erik Holm' } })] });
    open(ADMIN);
    await waitFor(() => expect(row()).not.toBeNull());
    const line = within(row()).getByText(/^Revoked /);
    expect(line.textContent).not.toContain(' by ');
    expect(line.textContent).toMatch(/2026/);
    const named = document.querySelector('[data-entry-id="e2"]') as HTMLElement;
    expect(within(named).getByText(/^Revoked .*2026.* by Erik Holm$/)).toBeInTheDocument();
  });

  it('reads no tenant reach before a session is known', async () => {
    const sent = server();
    open(null);
    await waitFor(() => expect(row()).not.toBeNull());
    expect(document.querySelector('[data-reach-line="unknown"]')).not.toBeNull();
    expect(sent.some((s) => s.path === REACH)).toBe(false);
  });

  it('tries the list again when asked', async () => {
    let failed = false;
    const sent = server({}, (s) => {
      if (s.path !== ACCESS || failed) return undefined;
      failed = true;
      return { status: 500 };
    });
    open(ADMIN);
    fireEvent.click(await screen.findByRole('button', { name: 'Try again' }));
    await waitFor(() => expect(row()).not.toBeNull());
    expect(sent.filter((s) => s.method === 'get' && s.path === ACCESS)).toHaveLength(2);
  });

  it('closes Register on Cancel or Escape without sending, and lets a chosen department go again', async () => {
    const sent = server();
    open(ADMIN);
    fireEvent.click(await screen.findByRole('button', { name: 'Register an agent' }));
    let dialog = await screen.findByRole('dialog', { name: 'Register an agent' });
    const trading = await within(dialog).findByLabelText(/^Trading/);
    fireEvent.click(trading);
    expect(trading).toBeChecked();
    fireEvent.click(trading);
    expect(trading).not.toBeChecked();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    fireEvent.click(screen.getByRole('button', { name: 'Register an agent' }));
    dialog = await screen.findByRole('dialog', { name: 'Register an agent' });
    fireEvent.keyDown(dialog, { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(sent.some((s) => s.method !== 'get')).toBe(false);
  });

  it('says a picker has nothing to choose when every department is closed and every product retired', async () => {
    server({}, (s) => {
      if (s.path === `${V1}/tenant/org-units`) return { status: 200, data: { items: [{ ...unit('d-old', 'Old desk'), active: false }], total: 1 } };
      if (s.path === `${V1}/tenant/products`) return { status: 200, data: { items: [{ ...product('p-old', 'Old product', 'd-old', []), status: 'retired' }], total: 1 } };
      return undefined;
    });
    open(ADMIN);
    fireEvent.click(await screen.findByRole('button', { name: 'Register an agent' }));
    const dialog = await screen.findByRole('dialog', { name: 'Register an agent' });
    await waitFor(() => expect(within(dialog).getAllByText('None yet.')).toHaveLength(2));
    expect(within(dialog).queryByLabelText('Old desk')).toBeNull();
    expect(within(dialog).queryByLabelText('Old product')).toBeNull();
  });
});
