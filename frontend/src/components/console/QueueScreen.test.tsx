import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import type { AxiosAdapter } from 'axios';
import type { ReactNode } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { LocaleProvider } from '@/shared/i18n/LocaleProvider';
import { installAdapter, queryWrapper, resetApiForTests, type Sent } from '@/shared/testing/api-adapter';
import { api } from '@/shared/utils/api-client';

import type { ProposalQueueRow } from '@/features/proposals/types';
import { QUEUE_PAGE, QueueScreen, offsetFrom, searchOf } from './QueueScreen';

// /console/queue (design/screens/console-queue.html): each row reads the
// server's own isMine, fromOrganisation and target, never a guess of the
// browser's; each tab asks for its own order; the queue pages by the route's
// limit, offset and total.

const nav = { search: '', replace: vi.fn() };

vi.mock('next/navigation', () => ({
  usePathname: () => '/console/queue',
  useRouter: () => ({ replace: nav.replace, push: vi.fn() }),
  useSearchParams: () => new URLSearchParams(nav.search),
}));

const PROPOSALS = '/api/v1/proposals';

const editor = {
  user: { id: 'u10', email: 'editor@bleqq.test', name: 'Ida Holm', locale: 'en' },
  tenant: null,
  roles: [],
  permissions: ['proposals.review'],
  platformRoles: [],
  enrolmentPending: false,
  passkeyCount: 1,
  stepUpValidUntil: null,
};

function proposal(overrides: Partial<ProposalQueueRow>): ProposalQueueRow {
  return {
    id: 'p-1',
    kind: 'new_obligation_version',
    status: 'open',
    title: 'Add version 2 of the research payment obligation',
    targetType: 'obligation',
    targetId: 'obl-1',
    changeId: null,
    payload: {},
    fieldSources: {},
    scopeSuggestion: [],
    sourceLabel: '',
    sourceUrl: '',
    effectiveFrom: null,
    origin: 'agent',
    agentRunId: 'run-1',
    model: 'agent pipeline 0.4',
    proposedBy: null,
    proposedByAgent: { key: 'watch-sweeper', version: 1 },
    fromOrganisation: false,
    reviewedBy: null,
    reviewedByAgent: null,
    correctedBy: null,
    correctedByAgent: null,
    reviewedAt: null,
    rejectionCode: '',
    reviewNote: '',
    appliedAt: null,
    isBatch: false,
    rowCount: 0,
    createdAt: '2026-09-16T07:12:00Z',
    target: null,
    isMine: false,
    ...overrides,
  };
}

/** The server: the session and the queue read, answering `rows` and `total` for every page. */
function serve(rows: ProposalQueueRow[], total = rows.length): Sent[] {
  return installAdapter((sent) => {
    if (sent.path === PROPOSALS) return { status: 200, data: { items: rows, total } };
    return { status: 403, data: { code: 'forbidden', detail: 'Not for this test.' } };
  }, { me: editor });
}

const queueReads = (sent: Sent[]) => sent.filter((s) => s.path === PROPOSALS).map((s) => s.params as Record<string, string>);

function renderScreen(): void {
  const { wrapper: Query } = queryWrapper();
  const shell = (children: ReactNode) => (
    <Query>
      <LocaleProvider locale="en">{children}</LocaleProvider>
    </Query>
  );
  render(shell(<QueueScreen />));
}

describe('the console queue', () => {
  beforeEach(() => {
    resetApiForTests();
    nav.search = '';
    nav.replace.mockReset();
  });

  it('marks "Yours" by the server\'s isMine, whoever the row names as proposer', async () => {
    serve([
      proposal({ id: 'p-mine', title: 'Mine by the server', isMine: true }),
      proposal({ id: 'p-named', title: 'Named but not mine', isMine: false, origin: 'user', proposedBy: { id: 'u10', name: 'Ida Holm' } }),
    ]);
    renderScreen();
    const mine = await screen.findByRole('link', { name: /Mine by the server/ });
    expect(within(mine).getByText('Yours')).toBeInTheDocument();
    expect(within(screen.getByRole('link', { name: /Named but not mine/ })).queryByText('Yours')).toBeNull();
  });

  it('names a bank\'s proposal by the organisation phrase when the server says fromOrganisation, agent run or not', async () => {
    serve([proposal({ id: 'p-bank', title: 'From a bank', fromOrganisation: true, agentRunId: 'run-9', model: 'bank agent 1.0' })]);
    renderScreen();
    const row = await screen.findByRole('link', { name: /From a bank/ });
    expect(within(row).getByText('A member of an organisation')).toBeInTheDocument();
    expect(within(row).queryByText('bank agent 1.0')).toBeNull();
  });

  it('names the record a row changes by the server\'s target, and none for a vocabulary change', async () => {
    serve([
      proposal({ id: 'p-t', title: 'With a target', target: { id: 'obl-1', title: 'Pay for research only under the permitted models', referenceLabel: 'Third-party payments', instrumentShortName: 'FFFS 2017:2' } }),
      proposal({ id: 'p-v', title: 'A vocabulary change', kind: 'vocabulary_create', target: null }),
    ]);
    renderScreen();
    const row = await screen.findByRole('link', { name: /With a target/ });
    expect(within(row).getByText('Pay for research only under the permitted models · FFFS 2017:2')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /A vocabulary change/ }).querySelector('[data-proposal-target]')).toBeNull();
  });

  it('reads Waiting oldest first and the decided tabs newest first', async () => {
    const sent = serve([proposal({})]);
    renderScreen();
    await screen.findByRole('link', { name: /Add version 2/ });
    expect(queueReads(sent)[0]).toMatchObject({ status: 'open', order: 'oldest', limit: String(QUEUE_PAGE) });

    for (const [tab, status] of [
      ['approved', 'approved'],
      ['rejected', 'rejected'],
    ] as const) {
      nav.search = `tab=${tab}`;
      const decided = serve([proposal({ status })]);
      renderScreen();
      await waitFor(() => expect(queueReads(decided).length).toBeGreaterThan(0));
      expect(queueReads(decided)[0]).toMatchObject({ status, order: 'newest' });
    }
  });

  it('pages by the route\'s total, saying which order it reads in, and moves by a whole page', async () => {
    nav.search = 'tab=approved&offset=100';
    const sent = serve([proposal({ status: 'approved' })], QUEUE_PAGE * 2 + 1);
    renderScreen();
    await screen.findByText(`101 to 101 of ${QUEUE_PAGE * 2 + 1}, newest first.`);
    expect(queueReads(sent)[0]).toMatchObject({ offset: '100' });

    fireEvent.click(screen.getByRole('button', { name: 'Next' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/console/queue?tab=approved&offset=200');
    fireEvent.click(screen.getByRole('button', { name: 'Previous' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/console/queue?tab=approved');
  });

  it('shows no paging when one page holds the whole tab, and says oldest first on Waiting', async () => {
    serve([proposal({})], 1);
    renderScreen();
    await screen.findByRole('link', { name: /Add version 2/ });
    expect(document.querySelector('[data-queue-paging]')).toBeNull();

    serve([proposal({})], QUEUE_PAGE + 1);
    renderScreen();
    expect(await screen.findByText(`1 to 1 of ${QUEUE_PAGE + 1}, oldest first.`)).toBeInTheDocument();
  });

  it('starts again at the first page when the tab changes', async () => {
    nav.search = 'offset=100';
    serve([proposal({})], QUEUE_PAGE + 1);
    renderScreen();
    await screen.findByRole('link', { name: /Add version 2/ });
    fireEvent.click(screen.getByRole('tab', { name: 'Approved' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/console/queue?tab=approved');
  });

  it('lists a batch once, with its row count, opening its own review screen', async () => {
    serve([proposal({ id: 'b-1', kind: 'obligation_scope', title: 'Add Client money to 12 obligations', isBatch: true, rowCount: 12, targetType: '', targetId: null })]);
    renderScreen();
    const row = await screen.findByRole('link', { name: /Add Client money to 12 obligations/ });
    expect(row).toHaveAttribute('href', '/console/queue/batches/b-1');
    expect(within(row).getByText('Re-tag')).toBeInTheDocument();
    expect(within(row).getByText('12 records')).toBeInTheDocument();
  });

  it('filters to a new record\'s kind from the address, and writes the choice back to it', async () => {
    nav.search = 'kind=new_instrument';
    const sent = serve([proposal({ kind: 'new_instrument', title: 'Add MAR managers\' transactions ITS', targetType: '', targetId: null })]);
    renderScreen();
    await screen.findByRole('link', { name: /MAR managers/ });
    expect(queueReads(sent)[0]).toMatchObject({ kind: 'new_instrument' });
    const kind = screen.getByRole('combobox', { name: 'Kind' });
    expect(kind).toHaveValue('new_instrument');

    fireEvent.change(kind, { target: { value: 'new_obligation' } });
    expect(nav.replace).toHaveBeenLastCalledWith('/console/queue?kind=new_obligation');
    fireEvent.change(kind, { target: { value: 'obligation' } });
    expect(nav.replace).toHaveBeenLastCalledWith('/console/queue?kind=obligation');
    // The law's own words arrive by the thousand too, and are approved as a kind of their own.
    expect(within(kind).getByRole('option', { name: 'New provision' })).toHaveValue('new_provision');
    fireEvent.change(kind, { target: { value: 'new_provision' } });
    expect(nav.replace).toHaveBeenLastCalledWith('/console/queue?kind=new_provision');

    nav.search = 'kind=new_obligation';
    const duties = serve([]);
    renderScreen();
    await waitFor(() => expect(queueReads(duties).length).toBeGreaterThan(0));
    expect(queueReads(duties)[0]).toMatchObject({ kind: 'new_obligation' });
  });

  it('lets Waiting select only what can be approved together, saying why each other row cannot', async () => {
    serve([
      proposal({ id: 'p-a', title: 'Add instrument A', kind: 'new_instrument' }),
      proposal({ id: 'p-b', title: 'Add instrument B', kind: 'new_instrument' }),
      proposal({ id: 'p-flag', title: 'A flagged one', riskFlags: ['embedded_instructions'] }),
      proposal({ id: 'p-mine', title: 'My own', isMine: true }),
      proposal({ id: 'p-batch', title: 'A batch', kind: 'obligation_scope', isBatch: true, rowCount: 3 }),
    ]);
    renderScreen();
    await screen.findByRole('link', { name: /Add instrument A/ });
    const box = (title: string) => screen.getByRole('checkbox', { name: `Select ${title}` });
    expect(box('Add instrument A')).toBeEnabled();
    expect(box('A flagged one')).toBeDisabled();
    expect(box('A flagged one')).toHaveAccessibleDescription('Flagged: open it and read it before you approve it.');
    expect(box('My own')).toHaveAccessibleDescription('Yours: someone else approves it.');
    expect(box('A batch')).toHaveAccessibleDescription('A batch is decided row by row on its own screen.');

    fireEvent.click(screen.getByRole('checkbox', { name: 'Select all 2 on this page' }));
    expect(box('Add instrument A')).toBeChecked();
    expect(box('Add instrument B')).toBeChecked();
    expect(box('A flagged one')).not.toBeChecked();
    const selection = screen.getByRole('region', { name: 'Selection' });
    expect(within(selection).getByText('2 selected')).toBeInTheDocument();

    fireEvent.click(box('Add instrument B'));
    expect(within(selection).getByText('1 selected')).toBeInTheDocument();
    expect((screen.getByRole('checkbox', { name: 'Select all 2 on this page' }) as HTMLInputElement).indeterminate).toBe(true);
    fireEvent.click(within(selection).getByRole('button', { name: 'Clear selection' }));
    expect(screen.queryByRole('region', { name: 'Selection' })).toBeNull();
  });

  it('offers no selection on the decided tabs', async () => {
    nav.search = 'tab=approved';
    serve([proposal({ status: 'approved', title: 'Decided already' })]);
    renderScreen();
    await screen.findByRole('link', { name: /Decided already/ });
    expect(screen.queryByRole('checkbox')).toBeNull();
  });

  it('confirms how many, approves each in turn through the approve route, and says what was refused and why', async () => {
    const rows = [proposal({ id: 'p-a', title: 'Add instrument A' }), proposal({ id: 'p-b', title: 'Add instrument B' })];
    const sent = installAdapter((s) => {
      if (s.path === PROPOSALS) return { status: 200, data: { items: rows, total: rows.length } };
      if (s.path === '/api/v1/proposals/p-a/approve') return { status: 200, data: { ...rows[0], status: 'approved' } };
      return { status: 409, data: { code: 'not_open', detail: 'This proposal was decided while you were looking at it.' } };
    }, { me: editor });
    renderScreen();
    await screen.findByRole('link', { name: /Add instrument A/ });
    fireEvent.click(screen.getByRole('checkbox', { name: 'Select all 2 on this page' }));
    fireEvent.click(screen.getByRole('button', { name: 'Approve 2 proposals' }));

    const dialog = screen.getByRole('dialog', { name: 'Approve 2 proposals?' });
    expect(dialog).toHaveAccessibleDescription(/exactly as if you opened it alone/);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Approve 2 proposals' }));

    const result = await screen.findByText('1 proposal approved.');
    const notice = result.closest('[data-approve-many-result]') as HTMLElement;
    expect(within(notice).getByText('1 was not approved:')).toBeInTheDocument();
    expect(within(notice).getByText('Add instrument B')).toBeInTheDocument();
    expect(within(notice).getByText('This proposal was decided while you were looking at it.')).toBeInTheDocument();
    expect(sent.filter((s) => s.method === 'post').map((s) => [s.path, s.body])).toEqual([
      ['/api/v1/proposals/p-a/approve', { note: '' }],
      ['/api/v1/proposals/p-b/approve', { note: '' }],
    ]);
    // The queue is read again once the run ends, and the selection is gone.
    await waitFor(() => expect(queueReads(sent).length).toBeGreaterThan(1));
    expect(screen.queryByRole('region', { name: 'Selection' })).toBeNull();
    fireEvent.click(within(notice).getByRole('button', { name: 'Done' }));
    await waitFor(() => expect(screen.queryByText('1 proposal approved.')).toBeNull());
  });

  it('approves all on the server in one call under the filters, then shows the run as it works and how it ended', async () => {
    const rows = [proposal({ id: 'p-a', title: 'Add instrument A' })];
    const idle = { status: 'idle', total: 0, approved: 0, refused: 0, refusals: [], startedAt: null, updatedAt: null };
    const running = { ...idle, status: 'running', total: 201, approved: 40, startedAt: '2026-11-09T13:10:00Z', updatedAt: '2026-11-09T13:10:05Z' };
    const finished = {
      ...running,
      status: 'finished',
      approved: 200,
      refused: 1,
      refusals: [{ id: 'p-9', title: 'Add instrument 9', code: 'invalid_transition', detail: 'This proposal was already decided.' }],
    };
    let run: unknown = idle;
    let reads = 0;
    const sent = installAdapter((s) => {
      if (s.path === PROPOSALS) return { status: 200, data: { items: rows, total: 201 } };
      if (s.path === `${PROPOSALS}/approve-all` && s.method === 'post') {
        run = running;
        return { status: 202, data: running };
      }
      if (s.path === `${PROPOSALS}/approve-all`) {
        reads += 1;
        if (run === running && reads > 2) run = finished;
        return { status: 200, data: run };
      }
      return { status: 403, data: { code: 'forbidden', detail: 'Not for this test.' } };
    }, { me: editor });
    nav.search = 'kind=new_obligation';
    renderScreen();
    await screen.findByRole('link', { name: /Add instrument A/ });
    fireEvent.click(screen.getByRole('button', { name: 'Approve all 201 proposals' }));
    const dialog = screen.getByRole('dialog', { name: 'Approve all 201 waiting proposals?' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Approve all 201 proposals' }));

    expect(await screen.findByText('Approving 40 of 201')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Approve all 201 proposals' })).toBeNull();
    const started = sent.filter((s) => s.method === 'post');
    expect(started.map((s) => [s.path, s.body])).toEqual([[`${PROPOSALS}/approve-all`, { kind: 'new_obligation' }]]);

    expect(await screen.findByText('200 proposals approved.', {}, { timeout: 10000 })).toBeInTheDocument();
    expect(screen.getByText('That step cannot be taken from where this stands now. Reload to see where it stands. The server’s answer: “This proposal was already decided.”')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Done' }));
    await waitFor(() => expect(screen.queryByText('200 proposals approved.')).toBeNull());
  });

  it('shows how far the run has got while it works', async () => {
    const rows = [proposal({ id: 'p-a', title: 'Add instrument A' }), proposal({ id: 'p-b', title: 'Add instrument B' })];
    let release: () => void = () => undefined;
    const held = new Promise<void>((resolve) => {
      release = resolve;
    });
    installAdapter((s) => {
      if (s.path === PROPOSALS) return { status: 200, data: { items: rows, total: rows.length } };
      return { status: 200, data: {} };
    }, { me: editor });
    // The second approval answers only when released, so the run is seen half done.
    const answer = api.defaults.adapter as AxiosAdapter;
    api.defaults.adapter = async (config) => {
      if (config.url?.endsWith('/p-b/approve') === true) await held;
      return answer(config);
    };
    renderScreen();
    await screen.findByRole('link', { name: /Add instrument A/ });
    fireEvent.click(screen.getByRole('checkbox', { name: 'Select all 2 on this page' }));
    fireEvent.click(screen.getByRole('button', { name: 'Approve 2 proposals' }));
    fireEvent.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Approve 2 proposals' }));
    expect(await screen.findByText('Approving 2 of 2')).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: 'Select Add instrument A' })).toBeDisabled();
    release();
    expect(await screen.findByText('2 proposals approved.')).toBeInTheDocument();
  });

  it('opens the re-tag form from the head and closes it again', async () => {
    serve([]);
    renderScreen();
    fireEvent.click(await screen.findByRole('button', { name: 'Ask for a re-tag' }));
    expect(screen.getByRole('heading', { name: 'Ask for a re-tag' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('heading', { name: 'Ask for a re-tag' })).toBeNull();
  });
});

describe('the queue address', () => {
  it('reads the offset as a whole page, and ignores one that is not', () => {
    expect(offsetFrom(new URLSearchParams('offset=200'))).toBe(200);
    expect(offsetFrom(new URLSearchParams('offset=150'))).toBe(100);
    expect(offsetFrom(new URLSearchParams('offset=-100'))).toBe(0);
    expect(offsetFrom(new URLSearchParams('offset=abc'))).toBe(0);
    expect(offsetFrom(new URLSearchParams(''))).toBe(0);
  });

  it('writes the offset only past the first page', () => {
    expect(searchOf({ kind: '', origin: '', notMine: false }, 'rejected', 100)).toBe('tab=rejected&offset=100');
    expect(searchOf({ kind: '', origin: '', notMine: false }, 'waiting', 0)).toBe('');
  });
});
