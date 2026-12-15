import { fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { MembersScreen } from '@/components/admin/MembersScreen';
import { installAdapter, queryWrapper, resetApiForTests } from '@/shared/testing/api-adapter';

// The members list (ID-01, SEB edition): a person joins the first time they
// sign in with Entra ID, so the screen lists members and offers no invitation.

const MEMBERS = '/api/v1/tenant/members';
const member = {
  userId: 'u1',
  name: 'Sara Lindqvist',
  email: 'sara@example-bank.test',
  title: 'Head of compliance',
  roles: [{ key: 'reader', kind: 'system', label: 'Reader' }],
  status: 'active',
  platformStaff: false,
  lastSeenAt: null,
  activeSessions: 2,
};

function renderScreen() {
  const { wrapper: Query } = queryWrapper();
  render(
    <Query>
      <MembersScreen />
    </Query>,
  );
}

beforeEach(() => {
  resetApiForTests();
});

describe('the members list', () => {
  it('lists each member with their roles and sessions, and offers no invitation', async () => {
    const sent = installAdapter((s) => (s.path === MEMBERS ? { status: 200, data: { items: [member], total: 1 } } : { status: 404 }));
    renderScreen();
    const row = await screen.findByRole('link', { name: /Sara Lindqvist/ });
    expect(row).toHaveAttribute('href', '/admin/members/u1');
    expect(row).toHaveTextContent('Reader');
    expect(row).toHaveTextContent('Head of compliance');
    expect(row).toHaveTextContent('Never signed in');
    expect(screen.queryByRole('button', { name: 'Invite a person' })).toBeNull();
    expect(screen.queryByRole('tablist')).toBeNull();
    expect(sent.some((s) => s.path.includes('invitations'))).toBe(false);
  });

  it('pages through an organisation of more than one page, fifty at a time', async () => {
    const sent = installAdapter((s) => {
      const offset = (s.params as { offset: number }).offset;
      return { status: 200, data: { items: [{ ...member, userId: `u${offset}`, name: `Member ${offset}` }], total: 120 } };
    });
    renderScreen();
    expect(await screen.findByRole('link', { name: /Member 0/ })).toBeInTheDocument();
    expect(sent[0]?.params).toEqual({ limit: 50, offset: 0 });
    expect(screen.getByRole('button', { name: 'Previous' })).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: 'Next' }));
    expect(await screen.findByRole('link', { name: /Member 50/ })).toHaveAttribute('href', '/admin/members/u50');
    fireEvent.click(screen.getByRole('button', { name: 'Next' }));
    expect(await screen.findByRole('link', { name: /Member 100/ })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Next' })).toBeDisabled();
  });

  it('shows no pager while everyone fits on one page', async () => {
    installAdapter(() => ({ status: 200, data: { items: [member], total: 1 } }));
    renderScreen();
    await screen.findByRole('link', { name: /Sara Lindqvist/ });
    expect(screen.queryByRole('button', { name: 'Next' })).toBeNull();
  });

  it('says when there is nobody yet', async () => {
    installAdapter(() => ({ status: 200, data: { items: [], total: 0 } }));
    renderScreen();
    expect(await screen.findByRole('heading', { name: 'Members', level: 1 })).toBeInTheDocument();
    expect(await screen.findByText('No members yet')).toBeInTheDocument();
    expect(screen.getByText(/Everyone who has signed in with Entra ID/)).toBeInTheDocument();
  });

  it('offers a retry when the list cannot be read', async () => {
    installAdapter(() => ({ status: 500, data: { code: 'server_error', detail: 'Down.' } }));
    renderScreen();
    expect(await screen.findByRole('button', { name: 'Try again' })).toBeInTheDocument();
  });
});
