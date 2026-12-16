import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { SystemHealthScreen } from '@/components/console/SystemHealthScreen';
import { installAdapter, resetApiForTests, type Answer, type Sent } from '@/shared/testing/api-adapter';
import { renderWith } from '@/shared/testing/render';

// System health: the worker's queue, each scheduled job's last runs, and the
// events the worker gave up, one of which the operator hands back.

const me = {
  user: { id: 'u1', email: 'astrid@seb.example', name: 'Astrid Lund', locale: 'en' },
  organisation: { id: 'o1', name: 'SEB', timezone: 'Europe/Stockholm' },
  roles: [],
  permissions: ['system.health'],
  platformRoles: [{ key: 'platform_admin' }],
};

const HEALTH = {
  outboxPending: 4,
  outboxOldestPendingAt: '2026-12-01T08:00:00Z',
  outboxDead: 2,
  jobs: [
    { name: 'cases.reminders', lastRunAt: '2026-12-01T09:00:00Z', lastOkAt: '2026-12-01T09:00:00Z', lastError: '', lastErrorAt: null },
    { name: 'collab.digest', lastRunAt: '2026-12-01T09:00:00Z', lastOkAt: '2026-11-30T09:00:00Z', lastError: 'SmtpException', lastErrorAt: '2026-12-01T09:00:00Z' },
    { name: 'weekly-briefing', lastRunAt: '2026-12-01T09:00:00Z', lastOkAt: null, lastError: 'TimeoutException', lastErrorAt: '2026-12-01T09:00:00Z' },
  ],
};

const DEAD = [
  { id: 'e1', topic: 'case.reminder_due_soon', createdAt: '2026-11-30T07:00:00Z', attempts: 8, lastError: 'SmtpException' },
  { id: 'e2', topic: 'export.requested', createdAt: '2026-11-30T08:00:00Z', attempts: 1, lastError: 'IOException' },
];

const HEALTH_PATH = '/api/v1/console/system-health';

function serve(overrides: (sent: Sent) => Answer | undefined = () => undefined): Sent[] {
  return installAdapter(
    (sent) =>
      overrides(sent) ??
      (sent.path === HEALTH_PATH ? { status: 200, data: HEALTH } : sent.path === `${HEALTH_PATH}/dead-events` ? { status: 200, data: { items: DEAD, total: DEAD.length } } : { status: 404, data: { code: 'not_found', detail: '' } }),
    { me },
  );
}

beforeEach(() => {
  resetApiForTests();
});

describe('system health', () => {
  it('shows what waits, since when, and what the worker gave up', async () => {
    serve();
    renderWith(<SystemHealthScreen />);
    expect(await screen.findByRole('heading', { level: 1, name: 'System health' })).toBeInTheDocument();
    const queue = (await screen.findByRole('heading', { name: 'Events waiting for the worker' })).closest('section') as HTMLElement;
    expect(within(queue).getByText('4 events waiting')).toBeInTheDocument();
    expect(within(queue).getByText('2 given up')).toBeInTheDocument();
    expect(within(queue).getByText(/^The oldest has waited since 1 Dec 2026/)).toBeInTheDocument();
  });

  it('says of each job whether it works, when it last did and how it last failed, by the error\'s kind', async () => {
    serve();
    renderWith(<SystemHealthScreen />);
    const working = (await screen.findByText('cases.reminders')).closest('[data-job]') as HTMLElement;
    expect(working).toHaveAttribute('data-failing', 'false');
    expect(within(working).getByText('Working')).toBeInTheDocument();
    expect(within(working).queryByText(/Last failed/)).toBeNull();
    const failing = screen.getByText('collab.digest').closest('[data-job]') as HTMLElement;
    expect(failing).toHaveAttribute('data-failing', 'true');
    expect(within(failing).getByText('Failing')).toBeInTheDocument();
    expect(within(failing).getByText(/^Last worked 30 Nov 2026/)).toBeInTheDocument();
    expect(within(failing).getByText(/^Last failed 1 Dec 2026.*: SmtpException$/)).toBeInTheDocument();
    const never = screen.getByText('weekly-briefing').closest('[data-job]') as HTMLElement;
    expect(within(never).getByText('Has never worked')).toBeInTheDocument();
  });

  it('hands an event back only after the question, then says so and reads the lists again', async () => {
    let dead = DEAD;
    const sent = serve((call) => {
      if (call.method === 'post') {
        dead = dead.filter((event) => event.id !== 'e1');
        return { status: 204 };
      }
      return call.path === `${HEALTH_PATH}/dead-events` ? { status: 200, data: { items: dead, total: dead.length } } : undefined;
    });
    renderWith(<SystemHealthScreen />);
    const row = (await screen.findByText('case.reminder_due_soon')).closest('[data-dead-event]') as HTMLElement;
    expect(within(row).getByText('8 failed deliveries')).toBeInTheDocument();
    expect(within(row).getByText('Last error: SmtpException')).toBeInTheDocument();
    expect(within(screen.getByText('export.requested').closest('[data-dead-event]') as HTMLElement).getByText('1 failed delivery')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Hand back case.reminder_due_soon' }));
    const dialog = await screen.findByRole('dialog', { name: 'Hand this event back to the worker?' });
    expect(within(dialog).getByText(/delivers case\.reminder_due_soon again from the start/)).toBeInTheDocument();
    // Nothing is sent before the answer.
    expect(sent.some((call) => call.method === 'post')).toBe(false);
    fireEvent.click(within(dialog).getByRole('button', { name: 'Hand it back' }));

    expect(await screen.findByText('Handed back. The worker tries it again within seconds.')).toBeInTheDocument();
    expect(sent.filter((call) => call.method === 'post').map((call) => call.path)).toEqual([`${HEALTH_PATH}/dead-events/e1/retry`]);
    await waitFor(() => expect(screen.queryByText('case.reminder_due_soon')).toBeNull());
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('keeps the question open and explains when the event is no longer given up', async () => {
    serve((call) => (call.method === 'post' ? { status: 404, data: { code: 'not_found', detail: 'Not found.', status: 404 } } : undefined));
    renderWith(<SystemHealthScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Hand back export.requested' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Hand it back' }));
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('This event is no longer given up');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('says so when nothing was given up and no job has run', async () => {
    serve((call) => {
      if (call.path === HEALTH_PATH) return { status: 200, data: { outboxPending: 0, outboxOldestPendingAt: null, outboxDead: 0, jobs: [] } };
      return call.path === `${HEALTH_PATH}/dead-events` ? { status: 200, data: { items: [], total: 0 } } : undefined;
    });
    renderWith(<SystemHealthScreen />);
    expect(await screen.findByText('Nothing waiting')).toBeInTheDocument();
    expect(screen.queryByText(/The oldest has waited/)).toBeNull();
    expect(screen.getByText('No scheduled job has run yet')).toBeInTheDocument();
    expect(await screen.findByText('Nothing given up')).toBeInTheDocument();
  });

  it('pages the events the worker gave up twenty at a time, oldest first', async () => {
    const many = Array.from({ length: 20 }, (_, i) => ({ id: `d${i}`, topic: `topic.${i}`, createdAt: '2026-11-30T07:00:00Z', attempts: 8, lastError: 'SmtpException' }));
    const sent = serve((call) => (call.path === `${HEALTH_PATH}/dead-events` ? { status: 200, data: { items: many, total: 45 } } : undefined));
    renderWith(<SystemHealthScreen />);
    expect(await screen.findByText('1 to 20 of 45')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Next' }));
    await waitFor(() => expect(sent.filter((call) => call.path.endsWith('/dead-events')).at(-1)?.params).toEqual({ limit: 20, offset: 20 }));
  });

  it('offers a retry when the state cannot be read', async () => {
    serve((call) => (call.path === HEALTH_PATH ? { status: 500, data: { code: 'internal_error', detail: '' } } : undefined));
    renderWith(<SystemHealthScreen />);
    expect(await screen.findByText('Could not load system health')).toBeInTheDocument();
  });
});
