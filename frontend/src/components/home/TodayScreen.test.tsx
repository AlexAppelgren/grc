import { render, screen, waitFor } from '@testing-library/react';
import type { ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import type { Home } from '@/features/home/types';
import type { Me } from '@/features/identity/types';
import { LocaleProvider } from '@/shared/i18n/LocaleProvider';
import { PermissionsProvider } from '@/shared/navigation/require-permission';
import { installAdapter, queryWrapper, resetApiForTests, type Sent } from '@/shared/testing/api-adapter';

import { TodayScreen } from './TodayScreen';

// / (design/screens/tenant-today.html): "Coming up" in the roadmap's own
// order, the lead card with its brand pill and confirmed "So what?",
// "Decide now" reading GET /me's counts with a permission-gated line, "Where
// we stand" with each line leading to its filtered list, the source foot, and
// the states the design card names.

const ME_PATH = '/api/v1/me';
const HOME_PATH = '/api/v1/home';
const STATUSES_PATH = '/api/v1/vocab/compliance_status';

const me: Me = {
  user: { id: 'u1', email: 'sara@example.test', name: 'Sara Lindqvist', locale: 'en' },
  organisation: { id: 't1', name: 'Example Bank AB', timezone: 'Europe/Stockholm' },
  roles: ['compliance_officer'],
  permissions: ['watch.read', 'roadmap.read', 'cases.triage', 'proposals.create'],
  platformRoles: [],
  stepUpValidUntil: null,
  counts: { triage: 3, proposals: 2, assignedToMe: 1, unreadNotifications: 0, signoffs: 1, riskAcceptances: 2, supportAccessRequests: 1, tenantReachRequests: 1 },
  lastVisitAt: null,
  notificationPrefs: null,
  headOf: [],
};

const fact = (key: string, label: string) => ({ ref: { key, kind: null, label }, confidence: null, suggested: false });

const lead: Home['lead'] = {
  id: 'c-1',
  stableKey: 'chg-fi-2026-research-payments',
  title: 'FI adopts amended rules on paying for investment research',
  status: 'active',
  authorityId: 'a-1',
  authorityLabel: 'Finansinspektionen',
  changeType: fact('adopted', 'Adopted rule'),
  flags: [],
  terms: [],
  suggestedUrgency: { key: 'act_now', kind: null, label: 'Act now' },
  publishedOn: '2026-09-15',
  publishedPrecision: 'day',
  keyDate: '2026-10-01',
  keyDateLabel: 'In force',
  keyDatePrecision: 'day',
  firstSeenAt: '2026-09-16T06:02:00Z',
  inFootprint: true,
  market: null,
  case: {
    id: 'case-1',
    category: 'new',
    subStatus: null,
    footprintMatch: true,
    obligationDecisions: [],
    ownerId: null,
    soWhatConfirmed: true,
    soWhatConfirmedAt: '2026-09-17T09:00:00Z',
    soWhatConfirmedByName: 'Sara Lind',
    soWhatText: 'Confirm the annual assessment criteria before the rules take effect.',
    urgency: { key: 'act_now', kind: null, label: 'Act now' },
    urgencyConfirmed: true,
  },
} as Home['lead'];

const home: Home = {
  date: '2026-09-21',
  comingUp: [
    {
      id: 'change_date:c-1',
      kind: 'regulatory',
      itemType: 'change_date',
      date: '2026-10-01',
      datePrecision: 'day',
      quarter: '2026-Q4',
      label: 'In force',
      title: 'FI adopts amended rules on paying for investment research',
      status: 'new',
      urgency: { key: 'act_now', kind: null, label: 'Act now' },
      sourceLabel: 'Finansinspektionen',
      changeId: 'c-1',
      owner: null,
      subject: null,
      obligations: [],
    },
  ],
  roadmapCount: 1,
  lead,
  briefingCount: 3,
  sources: { checked: 1, total: 2, failed: [{ lastCheckedAt: '2026-09-16T06:02:00Z', lastError: '502', lastStatus: 'failed', overdue: false, source: { id: 's-1', name: 'EBA news feed', kind: { key: 'authority_site', kind: null, label: 'Authority site' }, authority: null, checkFrequency: 'weekly', active: true } as never }] },
  standing: null,
};

const status = (key: string, kind: string) => ({ key, kind, label: key, labels: {}, usageNote: '', sortOrder: 0, active: true, isSystem: true, isDefault: false, usageCount: 0, extra: {} });
const STATUSES = [status('compliant', 'compliant'), status('partly_compliant', 'partly'), status('gap', 'gap'), status('not_assessed', 'not_assessed')];
const standing: NonNullable<Home['standing']> = { applying: 14, compliant: 8, partly: 3, gap: 1, notAssessed: 2, openGaps: 6 };
const REGISTER_READER = [...me.permissions, 'register.read'];

function shell(children: ReactNode, permissions: readonly string[] = me.permissions): ReactNode {
  const { wrapper: Query } = queryWrapper();
  return (
    <Query>
      <PermissionsProvider permissions={permissions}>
        <LocaleProvider locale="en">{children}</LocaleProvider>
      </PermissionsProvider>
    </Query>
  );
}

function serve(homeAnswer: { status: number; data?: unknown }, meAnswer: { status: number; data?: unknown } = { status: 200, data: me }): Sent[] {
  return installAdapter((sent) => {
    if (sent.path === ME_PATH) return meAnswer;
    if (sent.path === HOME_PATH) return homeAnswer;
    if (sent.path === STATUSES_PATH) return { status: 200, data: STATUSES };
    return { status: 403, data: { code: 'forbidden', detail: 'Not for this test.' } };
  });
}

beforeEach(() => {
  resetApiForTests();
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe('TodayScreen', () => {
  it('shows the lead card with the brand pill and the confirmed So what, and Coming up in the roadmap order', async () => {
    serve({ status: 200, data: home });
    render(shell(<TodayScreen />));

    expect(await screen.findByRole('heading', { level: 1, name: 'What is coming, and where we stand' })).toBeInTheDocument();
    expect(screen.getByText('Lead', { exact: true })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'FI adopts amended rules on paying for investment research' })).toBeInTheDocument();
    expect(screen.getByText('Confirm the annual assessment criteria before the rules take effect.')).toBeInTheDocument();
    expect(screen.queryByText('Drafted by AI, not yet confirmed by a person')).not.toBeInTheDocument();
    expect(screen.getByText('1 dated item ahead')).toBeInTheDocument();
  });

  it('counts the rest of the week from GET /home and asks nothing of the briefing', async () => {
    const sent = serve({ status: 200, data: home });
    render(shell(<TodayScreen />));

    expect(await screen.findByText('2 more items this week')).toBeInTheDocument();
    expect(sent.map((request) => request.path)).not.toContain('/api/v1/briefings/current');
  });

  it('reads Decide now from GET /me, and hides a line the permission list does not unlock', async () => {
    serve({ status: 200, data: home }, { status: 200, data: { ...me, permissions: ['watch.read', 'roadmap.read'] } });
    render(shell(<TodayScreen />, ['watch.read', 'roadmap.read']));

    expect(await screen.findByText('1 case assigned to you.')).toBeInTheDocument();
    expect(screen.queryByText(/needs triage/)).not.toBeInTheDocument();
    expect(screen.queryByText(/pending review/)).not.toBeInTheDocument();
    expect(screen.queryByText(/sign-off/)).not.toBeInTheDocument();
    expect(screen.queryByText(/risk acceptance/)).not.toBeInTheDocument();
    expect(screen.queryByText(/organisation reach/)).not.toBeInTheDocument();
  });

  it('shows each decision the permissions unlock with the way to where it is decided', async () => {
    const decider = ['watch.read', 'roadmap.read', 'cases.signoff', 'risk.accept.approve', 'security.manage'];
    serve({ status: 200, data: home }, { status: 200, data: { ...me, permissions: decider } });
    render(shell(<TodayScreen />, decider));

    expect(await screen.findByRole('link', { name: '1 case waiting for your sign-off.' })).toHaveAttribute('href', '/watch?tab=inProgress');
    expect(screen.getByRole('link', { name: '2 risk acceptances to approve.' })).toHaveAttribute('href', '/gaps');
    expect(screen.getByRole('link', { name: '1 organisation reach request to decide.' })).toHaveAttribute('href', '/admin/security');
    expect(screen.queryByText(/needs triage/)).not.toBeInTheDocument();
  });

  it("leads from the proposals line to the organisation's own queue for someone who may decide there, and nowhere for anyone else", async () => {
    const decider = ['watch.read', 'roadmap.read', 'proposals.create', 'private_records.approve'];
    serve({ status: 200, data: home }, { status: 200, data: { ...me, permissions: decider } });
    const first = render(shell(<TodayScreen />, decider));
    expect(await screen.findByRole('link', { name: '2 of your proposals pending review.' })).toHaveAttribute('href', '/private-records');
    first.unmount();

    const proposer = ['watch.read', 'roadmap.read', 'proposals.create'];
    serve({ status: 200, data: home }, { status: 200, data: { ...me, permissions: proposer } });
    render(shell(<TodayScreen />, proposer));
    expect(await screen.findByText('2 of your proposals pending review.')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: '2 of your proposals pending review.' })).toBeNull();
  });

  it('a waiting decision alone keeps the page off the empty state', async () => {
    const quiet: Home = { date: '2026-09-21', comingUp: [], roadmapCount: 0, lead: null, briefingCount: null, sources: null, standing: null };
    const zeros = { triage: 0, proposals: 0, assignedToMe: 0, unreadNotifications: 0, signoffs: 0, riskAcceptances: 0, supportAccessRequests: 0, tenantReachRequests: 1 };
    serve({ status: 200, data: quiet }, { status: 200, data: { ...me, permissions: ['security.manage'], counts: zeros } });
    render(shell(<TodayScreen />, ['security.manage']));

    expect(await screen.findByRole('link', { name: '1 organisation reach request to decide.' })).toBeInTheDocument();
    expect(screen.queryByText('Nothing to show yet')).not.toBeInTheDocument();
  });

  it('hides the source foot when the reader has no watch.read (null, not zeros)', async () => {
    serve({ status: 200, data: { ...home, lead: null, sources: null } });
    render(shell(<TodayScreen />));

    await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toBeInTheDocument());
    expect(screen.queryByText(/Sources:/)).not.toBeInTheDocument();
    expect(screen.queryByText('Lead', { exact: true })).not.toBeInTheDocument();
  });

  it('a quiet tenant (nothing dated, no lead, no sources, nothing to decide) gets the empty state, not a blank page', async () => {
    const quiet: Home = { date: '2026-09-21', comingUp: [], roadmapCount: 0, lead: null, briefingCount: null, sources: null, standing: null };
    const quietMe: Me = { ...me, counts: { triage: 0, proposals: 0, assignedToMe: 0, unreadNotifications: 0, signoffs: 0, riskAcceptances: 0, supportAccessRequests: 0, tenantReachRequests: 0 } };
    serve({ status: 200, data: quiet }, { status: 200, data: quietMe });
    render(shell(<TodayScreen />));

    expect(await screen.findByText('Nothing to show yet')).toBeInTheDocument();
  });

  // The empty state's way to the regulatory scope shows only to a holder of a
  // permission that opens it: anyone else would land on the restricted page.
  it.each([['footprint.request'], ['footprint.approve']])('offers a holder of %s the way to the regulatory scope from the empty state', async (permission) => {
    const quiet: Home = { date: '2026-09-21', comingUp: [], roadmapCount: 0, lead: null, briefingCount: null, sources: null, standing: null };
    const quietMe: Me = { ...me, counts: { triage: 0, proposals: 0, assignedToMe: 0, unreadNotifications: 0, signoffs: 0, riskAcceptances: 0, supportAccessRequests: 0, tenantReachRequests: 0 } };
    serve({ status: 200, data: quiet }, { status: 200, data: quietMe });
    render(shell(<TodayScreen />, ['watch.read', permission]));

    expect(await screen.findByText('Nothing to show yet')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Set the regulatory scope under Admin' })).toHaveAttribute('href', '/admin/footprint');
  });

  it('leaves the link out of the empty state for a member who cannot open the regulatory scope', async () => {
    const quiet: Home = { date: '2026-09-21', comingUp: [], roadmapCount: 0, lead: null, briefingCount: null, sources: null, standing: null };
    const quietMe: Me = { ...me, counts: { triage: 0, proposals: 0, assignedToMe: 0, unreadNotifications: 0, signoffs: 0, riskAcceptances: 0, supportAccessRequests: 0, tenantReachRequests: 0 } };
    serve({ status: 200, data: quiet }, { status: 200, data: quietMe });
    render(shell(<TodayScreen />, ['watch.read', 'roadmap.read', 'audit.read']));

    expect(await screen.findByText('Nothing to show yet')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Set the regulatory scope under Admin' })).toBeNull();
  });

  it('open decisions keep the page off the empty state even when nothing is dated', async () => {
    const quiet: Home = { date: '2026-09-21', comingUp: [], roadmapCount: 0, lead: null, briefingCount: null, sources: null, standing: null };
    serve({ status: 200, data: quiet });
    render(shell(<TodayScreen />));

    expect(await screen.findByText('1 case assigned to you.')).toBeInTheDocument();
    expect(screen.queryByText('Nothing to show yet')).not.toBeInTheDocument();
  });

  it('renders the error state and retries', async () => {
    let calls = 0;
    installAdapter((sent) => {
      if (sent.path === ME_PATH) return { status: 200, data: me };
      if (sent.path === HOME_PATH) {
        calls += 1;
        return calls === 1 ? { status: 500, data: {} } : { status: 200, data: home };
      }
      return { status: 403, data: {} };
    });
    render(shell(<TodayScreen />));

    expect(await screen.findByText('Could not load Today')).toBeInTheDocument();
    screen.getByRole('button', { name: 'Try again' }).click();
    expect(await screen.findByRole('heading', { name: 'FI adopts amended rules on paying for investment research' })).toBeInTheDocument();
  });

  it('shows where we stand, each category leading to the inventory filtered to it and the open gaps to /gaps', async () => {
    serve({ status: 200, data: { ...home, standing } });
    render(shell(<TodayScreen />, REGISTER_READER));

    expect(await screen.findByRole('heading', { name: 'Where we stand' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: '14 obligations apply to us.' })).toHaveAttribute('href', '/inventory?applicability=applies');
    expect(await screen.findByRole('link', { name: 'Partly compliant' })).toHaveAttribute('href', '/inventory?applicability=applies&complianceStatus=partly_compliant');
    expect(screen.getByRole('link', { name: 'Compliant' })).toHaveAttribute('href', '/inventory?applicability=applies&complianceStatus=compliant');
    expect(screen.getByRole('link', { name: 'Gap' })).toHaveAttribute('href', '/inventory?applicability=applies&complianceStatus=gap');
    expect(screen.getByRole('link', { name: 'Not assessed' })).toHaveAttribute('href', '/inventory?applicability=applies&complianceStatus=not_assessed');
    expect(screen.getByText('6 gaps open or in remediation')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'See the gaps' })).toHaveAttribute('href', '/gaps');
  });

  it('says so, and leads to the inventory, when the register holds nothing yet', async () => {
    const nothing = { applying: 0, compliant: 0, partly: 0, gap: 0, notAssessed: 0, openGaps: 0 };
    serve({ status: 200, data: { ...home, standing: nothing } });
    render(shell(<TodayScreen />, REGISTER_READER));

    expect(await screen.findByText(/Nothing is recorded in the register yet/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Open the inventory' })).toHaveAttribute('href', '/inventory');
    expect(screen.queryByRole('link', { name: 'See the gaps' })).not.toBeInTheDocument();
  });

  it('leaves where we stand out for a reader without register.read, and never asks for the statuses', async () => {
    const sent = serve({ status: 200, data: home });
    render(shell(<TodayScreen />));

    expect(await screen.findByRole('heading', { name: 'FI adopts amended rules on paying for investment research' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Where we stand' })).not.toBeInTheDocument();
    expect(sent.some((request) => request.path === STATUSES_PATH)).toBe(false);
  });

  it('where we stand alone keeps the page off the empty state', async () => {
    const quiet: Home = { date: '2026-09-21', comingUp: [], roadmapCount: 0, lead: null, briefingCount: null, sources: null, standing };
    const quietMe: Me = { ...me, counts: { triage: 0, proposals: 0, assignedToMe: 0, unreadNotifications: 0, signoffs: 0, riskAcceptances: 0, supportAccessRequests: 0, tenantReachRequests: 0 } };
    serve({ status: 200, data: quiet }, { status: 200, data: quietMe });
    render(shell(<TodayScreen />, REGISTER_READER));

    expect(await screen.findByRole('heading', { name: 'Where we stand' })).toBeInTheDocument();
    expect(screen.queryByText('Nothing to show yet')).not.toBeInTheDocument();
  });
});

describe('Getting started on Today', () => {
  const TENANT_PATH = '/api/v1/tenant';
  const tenant = (done: boolean[]) => ({
    id: 'ta',
    name: 'Example Bank AB',
    slug: 'example-bank',
    timezone: 'Europe/Stockholm',
    status: 'active',
    defaultLanguage: null,
    contentLanguages: [],
    aiEnabled: true,
    onboarding: { stepsDone: done.filter(Boolean).length, steps: ['profile', 'members', 'footprint'].map((key, i) => ({ key, done: done[i] ?? false })) },
  });
  const ADMIN = [...me.permissions, 'security.manage'];

  function serveWith(answer: unknown): Sent[] {
    return installAdapter((sent) => {
      if (sent.path === ME_PATH) return { status: 200, data: me };
      if (sent.path === HOME_PATH) return { status: 200, data: home };
      if (sent.path === TENANT_PATH) return { status: 200, data: answer };
      return { status: 403, data: { code: 'forbidden', detail: 'Not for this test.' } };
    });
  }

  it('shows the open steps to an administrator, each a link to where it is done', async () => {
    serveWith(tenant([false, true, false]));
    render(shell(<TodayScreen />, ADMIN));
    const card = (await screen.findByText('Set the regulatory scope')).closest('[data-today-onboarding]') as HTMLElement;
    expect(card).not.toBeNull();
    expect(screen.getByRole('link', { name: 'Set the regulatory scope' })).toHaveAttribute('href', '/admin/footprint');
    // The title is the link: it is not repeated beneath itself.
    expect(screen.getAllByText('Set the regulatory scope')).toHaveLength(1);
  });

  it('leaves it out once every step is done, and for someone who cannot work through it', async () => {
    serveWith(tenant([true, true, true]));
    const { unmount } = render(shell(<TodayScreen />, ADMIN));
    await screen.findByRole('heading', { level: 1 });
    await waitFor(() => expect(document.querySelector('[data-today-onboarding]')).toBeNull());
    unmount();

    const sent = serveWith(tenant([false, false, false]));
    render(shell(<TodayScreen />));
    await screen.findByRole('heading', { level: 1 });
    expect(document.querySelector('[data-today-onboarding]')).toBeNull();
    expect(sent.some((request) => request.path === TENANT_PATH)).toBe(false);
  });
});
