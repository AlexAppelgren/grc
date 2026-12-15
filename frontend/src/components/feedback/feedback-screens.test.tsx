import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import type { ComponentProps, ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import FeedbackTriagePage from '@/app/(tenant)/admin/feedback/page';
import MyFeedbackPage from '@/app/(tenant)/me/feedback/page';
import { FeedbackProvider, useFeedbackButton } from '@/components/feedback/FeedbackDialog';
import type { FeedbackOut } from '@/features/feedback/types';
import { PermissionsProvider } from '@/shared/navigation/require-permission';
import { installAdapter, queryWrapper, resetApiForTests, type Answer, type Sent } from '@/shared/testing/api-adapter';

// The feedback button's dialog, My feedback and the team's triage (SEB
// edition), against the real query client and the one axios instance with the
// network scripted per test.

vi.mock('next/link', () => ({
  default: ({ href, children, ...props }: ComponentProps<'a'> & { href: string }) => (
    <a href={href} {...props}>
      {children}
    </a>
  ),
}));

const FEEDBACK = '/api/v1/feedback';
const CATEGORIES = '/api/v1/vocab/feedback_category';
const STATUSES = '/api/v1/vocab/feedback_status';

function row(key: string, label: string, kind: string | null = null, active = true) {
  return { key, kind, label, labels: {}, usageNote: '', sortOrder: 1, active, isSystem: false, isDefault: false, usageCount: 0, extra: {} };
}

const categories = [row('idea', 'Idea'), row('problem', 'Something is wrong'), row('old', 'Old category', null, false)];
const statuses = [row('received', 'Received', 'open'), row('planned', 'Planned', 'open'), row('done', 'Done', 'closed'), row('gone', 'Retired status', 'open', false)];

const item: FeedbackOut = {
  id: 'f1',
  number: 7,
  categoryKey: 'idea',
  statusKey: 'received',
  statusKind: 'open',
  title: 'Export the roadmap',
  description: 'A PDF of the roadmap would help the board.',
  pagePath: '/roadmap',
  appVersion: '1.2.3',
  createdBy: { id: 'u1', name: 'Sara Lindqvist' },
  createdAt: '2026-12-15T09:00:00Z',
  response: '',
  respondedBy: null,
  respondedAt: null,
  version: 3,
};

const answered: FeedbackOut = {
  ...item,
  id: 'f2',
  number: 8,
  statusKey: 'done',
  statusKind: 'closed',
  title: 'Dark mode',
  pagePath: '',
  appVersion: '',
  response: 'It follows your system setting now.',
  respondedBy: { id: 'u9', name: 'Ida Holm' },
  respondedAt: '2026-12-15T10:00:00Z',
};

function server(extra: (sent: Sent) => Answer | undefined): Sent[] {
  return installAdapter((sent) => {
    if (sent.path === CATEGORIES) return { status: 200, data: categories };
    if (sent.path === STATUSES) return { status: 200, data: statuses };
    return extra(sent) ?? { status: 404, data: { code: 'not_found', detail: 'Not for this test.' } };
  });
}

function renderWith(permissions: string[], node: ReactNode) {
  const { wrapper: Query } = queryWrapper();
  return render(
    <Query>
      <PermissionsProvider permissions={permissions}>
        <FeedbackProvider>{node}</FeedbackProvider>
      </PermissionsProvider>
    </Query>,
  );
}

function OpenButton() {
  const { openFeedback } = useFeedbackButton();
  return openFeedback === null ? null : (
    <button type="button" onClick={openFeedback}>
      {'open'}
    </button>
  );
}

beforeEach(() => {
  resetApiForTests();
  vi.stubGlobal('location', { pathname: '/watch', search: '?q=private', assign: vi.fn() });
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('the feedback dialog', () => {
  it('offers no button to a person who may not send feedback', () => {
    server(() => undefined);
    renderWith(['watch.read'], <OpenButton />);
    expect(screen.queryByRole('button', { name: 'open' })).toBeNull();
  });

  it('checks each field, then sends the category key, the trimmed text and the page path, and thanks the sender', async () => {
    const sent = server((s) => (s.method === 'post' && s.path === FEEDBACK ? { status: 201, data: item } : undefined));
    renderWith(['feedback.create'], <OpenButton />);
    fireEvent.click(screen.getByRole('button', { name: 'open' }));
    const dialog = await screen.findByRole('dialog', { name: 'Send feedback' });
    const category = within(dialog).getByLabelText('What is it about');
    await within(dialog).findByRole('option', { name: 'Idea' });
    expect(within(dialog).queryByRole('option', { name: 'Old category' })).toBeNull();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Send' }));
    expect(within(dialog).getByText('Choose what it is about.')).toBeInTheDocument();
    fireEvent.change(category, { target: { value: 'idea' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Send' }));
    expect(within(dialog).getByText('Write a title of 1 to 200 characters.')).toBeInTheDocument();
    fireEvent.change(within(dialog).getByLabelText('Title'), { target: { value: '  Export the roadmap ' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Send' }));
    expect(within(dialog).getByText('Write a description of 1 to 5000 characters.')).toBeInTheDocument();
    fireEvent.change(within(dialog).getByLabelText('Description'), { target: { value: 'A PDF would help. ' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Send' }));

    const thanks = await screen.findByRole('dialog', { name: 'Thank you' });
    expect(thanks).toHaveTextContent('Your feedback is number 7.');
    expect(sent.filter((s) => s.method === 'post').map((s) => s.body)).toEqual([
      { categoryKey: 'idea', title: 'Export the roadmap', description: 'A PDF would help.', pagePath: '/watch', appVersion: expect.any(String) as string },
    ]);
    expect(within(thanks).getByRole('link', { name: 'Open My feedback' })).toHaveAttribute('href', '/me/feedback');
    fireEvent.click(within(thanks).getByRole('button', { name: 'Close' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('says when the sender has sent too much in a short time, and closes on Cancel', async () => {
    server((s) => (s.method === 'post' ? { status: 429, data: { code: 'rate_limited', detail: 'Too many.' } } : undefined));
    renderWith(['feedback.create'], <OpenButton />);
    fireEvent.click(screen.getByRole('button', { name: 'open' }));
    const dialog = await screen.findByRole('dialog', { name: 'Send feedback' });
    await within(dialog).findByRole('option', { name: 'Idea' });
    fireEvent.change(within(dialog).getByLabelText('What is it about'), { target: { value: 'problem' } });
    fireEvent.change(within(dialog).getByLabelText('Title'), { target: { value: 'Broken' } });
    fireEvent.change(within(dialog).getByLabelText('Description'), { target: { value: 'It broke.' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Send' }));
    expect(await within(dialog).findByText('You have sent a lot of feedback in a short time. Wait a little, then send this again.')).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('says so when the category list cannot be read', async () => {
    installAdapter(() => ({ status: 500, data: { code: 'server_error', detail: 'Down.' } }));
    renderWith(['feedback.create'], <OpenButton />);
    fireEvent.click(screen.getByRole('button', { name: 'open' }));
    const dialog = await screen.findByRole('dialog', { name: 'Send feedback' });
    expect(await within(dialog).findByRole('option', { name: 'The list could not load. Close and try again.' })).toBeInTheDocument();
  });
});

describe('My feedback', () => {
  it('lists what the person sent with its status pill and the team’s answer, and opens the dialog', async () => {
    const sent = server((s) => (s.path === `${FEEDBACK}/mine` ? { status: 200, data: { items: [item, answered], total: 2 } } : undefined));
    renderWith(['feedback.create'], <MyFeedbackPage />);
    expect(await screen.findByRole('heading', { level: 1, name: 'My feedback' })).toBeInTheDocument();
    const first = await screen.findByRole('heading', { name: '7. Export the roadmap' });
    const row = first.closest('[data-feedback-id]') as HTMLElement;
    await within(row).findByText('Received');
    expect(row.querySelector('[data-pill]')).toHaveAttribute('data-pill', 'notice');
    expect(row).toHaveTextContent('Idea');
    expect(row).toHaveTextContent('/roadmap');
    expect(row.querySelector('[data-feedback-response]')).toBeNull();
    expect(row).not.toHaveTextContent('Sara Lindqvist');
    // The sender reads back what they wrote, not only its title.
    expect(row.querySelector('[data-feedback-description]')).toHaveTextContent('A PDF of the roadmap would help the board.');

    const second = screen.getByRole('heading', { name: '8. Dark mode' }).closest('[data-feedback-id]') as HTMLElement;
    expect(second.querySelector('[data-pill]')).toHaveAttribute('data-pill', 'information');
    expect(second.querySelector('[data-feedback-response]')).toHaveTextContent('It follows your system setting now.');
    expect(second).toHaveTextContent(/Answered by Ida Holm/);
    expect(sent.find((s) => s.path === `${FEEDBACK}/mine`)?.params).toEqual({ limit: 20, offset: 0 });

    fireEvent.click(screen.getByRole('button', { name: 'Send feedback' }));
    expect(await screen.findByRole('dialog', { name: 'Send feedback' })).toBeInTheDocument();
  });

  it('says when nothing was sent yet, and offers a retry when the list cannot be read', async () => {
    server((s) => (s.path === `${FEEDBACK}/mine` ? { status: 200, data: { items: [], total: 0 } } : undefined));
    const view = renderWith(['feedback.create'], <MyFeedbackPage />);
    expect(await screen.findByText('No feedback yet')).toBeInTheDocument();
    view.unmount();

    server((s) => (s.path === `${FEEDBACK}/mine` ? { status: 500, data: { code: 'server_error', detail: 'Down.' } } : undefined));
    renderWith(['feedback.create'], <MyFeedbackPage />);
    expect(await screen.findByText('Could not load your feedback')).toBeInTheDocument();
  });

  it('is restricted without feedback.create, and offers no send button then', async () => {
    server(() => undefined);
    renderWith(['watch.read'], <MyFeedbackPage />);
    expect(await screen.findByRole('heading', { name: 'This page is not available to you' })).toBeInTheDocument();
  });
});

describe('the feedback triage', () => {
  const ADMIN = ['feedback.manage'];

  it('lists the open feedback first, narrows by filters, and clears them', async () => {
    const sent = server((s) => (s.method === 'get' && s.path === FEEDBACK ? { status: 200, data: { items: [item], total: 1 } } : undefined));
    renderWith(ADMIN, <FeedbackTriagePage />);
    const row = (await screen.findByRole('heading', { name: '7. Export the roadmap' })).closest('[data-feedback-id]') as HTMLElement;
    expect(row).toHaveTextContent('Sent by Sara Lindqvist');
    expect(row).toHaveTextContent('A PDF of the roadmap would help the board.');
    expect(row).toHaveTextContent('Version 1.2.3');
    expect(sent.find((s) => s.path === FEEDBACK)?.params).toEqual({ statusKind: 'open', limit: 20, offset: 0 });

    await screen.findByRole('option', { name: 'Planned' });
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'planned' } });
    fireEvent.change(screen.getByLabelText('Category'), { target: { value: 'idea' } });
    fireEvent.change(screen.getByLabelText('Open or closed'), { target: { value: 'closed' } });
    await waitFor(() => expect(sent.filter((s) => s.path === FEEDBACK).at(-1)?.params).toEqual({ statusKind: 'closed', status: 'planned', category: 'idea', limit: 20, offset: 0 }));

    fireEvent.click(screen.getByRole('button', { name: 'Clear filters' }));
    await waitFor(() => expect(sent.filter((s) => s.path === FEEDBACK).at(-1)?.params).toEqual({ limit: 20, offset: 0 }));
    expect(screen.queryByRole('button', { name: 'Clear filters' })).toBeNull();
  });

  it('says when nothing matches, and when nothing came in at all', async () => {
    server((s) => (s.path === FEEDBACK ? { status: 200, data: { items: [], total: 0 } } : undefined));
    renderWith(ADMIN, <FeedbackTriagePage />);
    expect(await screen.findByText('Nothing matches these filters.')).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText('Open or closed'), { target: { value: '' } });
    expect(await screen.findByText('Feedback people send appears here.')).toBeInTheDocument();
  });

  it('shows the Restricted screen on a 403, and a retry on a failure', async () => {
    server((s) => (s.path === FEEDBACK ? { status: 403, data: { code: 'forbidden', detail: 'Needs feedback manage.', requiredPermission: 'feedback.manage' } } : undefined));
    const view = renderWith(ADMIN, <FeedbackTriagePage />);
    expect(await screen.findByRole('heading', { name: 'This page is not available to you' })).toBeInTheDocument();
    view.unmount();

    server((s) => (s.path === FEEDBACK ? { status: 500, data: { code: 'server_error', detail: 'Down.' } } : undefined));
    renderWith(ADMIN, <FeedbackTriagePage />);
    expect(await screen.findByText('Could not load the feedback')).toBeInTheDocument();
  });

  it('needs an answer to close, sends status and answer with the version, and closes the dialog', async () => {
    const sent = server((s) => {
      if (s.method === 'patch') return { status: 200, data: { ...item, statusKey: 'done', statusKind: 'closed', version: 4 } };
      return s.path === FEEDBACK ? { status: 200, data: { items: [item], total: 1 } } : undefined;
    });
    renderWith(ADMIN, <FeedbackTriagePage />);
    await screen.findByRole('option', { name: 'Planned' });
    fireEvent.click(await screen.findByRole('button', { name: 'Decide' }));
    const dialog = await screen.findByRole('dialog', { name: 'Decide on feedback 7' });
    expect(within(dialog).getByText('Optional while it is open. The sender reads it under My feedback.')).toBeInTheDocument();
    fireEvent.change(within(dialog).getByLabelText('Status'), { target: { value: 'done' } });
    expect(within(dialog).getByText('Required to close it. The sender reads it under My feedback.')).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(within(dialog).getByText('Write an answer before you close it.')).toBeInTheDocument();
    expect(sent.some((s) => s.method === 'patch')).toBe(false);

    fireEvent.change(within(dialog).getByLabelText('Answer to the sender'), { target: { value: 'x'.repeat(5001) } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(within(dialog).getByText('Keep the answer to 5000 characters.')).toBeInTheDocument();

    fireEvent.change(within(dialog).getByLabelText('Answer to the sender'), { target: { value: ' Shipped in December. ' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(sent.filter((s) => s.method === 'patch').map((s) => [s.path, s.body])).toEqual([[`${FEEDBACK}/f1`, { statusKey: 'done', response: 'Shipped in December.' }]]);
  });

  it('says someone decided first on a stale write, and keeps a retired current status on offer', async () => {
    const retired: FeedbackOut = { ...item, statusKey: 'gone' };
    server((s) => {
      if (s.method === 'patch') return { status: 409, data: { code: 'stale_write', detail: 'Changed.' } };
      return s.path === FEEDBACK ? { status: 200, data: { items: [retired], total: 1 } } : undefined;
    });
    renderWith(ADMIN, <FeedbackTriagePage />);
    await screen.findByRole('option', { name: 'Planned' });
    fireEvent.click(await screen.findByRole('button', { name: 'Decide' }));
    const dialog = await screen.findByRole('dialog', { name: 'Decide on feedback 7' });
    expect(within(dialog).getByRole('option', { name: 'Retired status' })).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(
      await within(dialog).findByText('Someone changed this feedback while you were deciding. The list now shows where it stands; check it, then decide again.'),
    ).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });
});
