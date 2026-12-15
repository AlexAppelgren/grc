import { screen, within } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { SecurityLogScreen } from '@/components/admin/SecurityLogScreen';
import type { LoginEvent } from '@/features/tenant-admin/types';
import { installAdapter, resetApiForTests } from '@/shared/testing/api-adapter';
import { renderWith } from '@/shared/testing/render';

// The security log (ID-11) as the API of this edition writes it: one event
// key for a sign-in whether it went through or not, Entra ID and workload
// identities as the methods, and a reason given as a key.

const admin = {
  user: { id: 'u1', email: 'astrid@seb.example', name: 'Astrid Lund', locale: 'en' },
  tenant: null,
  roles: [],
  permissions: ['security_log.read'],
  platformRoles: [],
  enrolmentPending: false,
  passkeyCount: 0,
  stepUpValidUntil: null,
};

function event(id: number, overrides: Partial<LoginEvent>): LoginEvent {
  return { id, occurredAt: '2026-12-01T08:00:00Z', method: 'entra', event: 'sign_in', success: true, failureReason: '', userId: 'u2', email: 'karin@seb.example', ip: '10.0.0.7', userAgent: '', ...overrides };
}

const EVENTS = [
  event(5, { event: 'feed_used', method: 'feed_address', ip: null }),
  event(4, { event: 'principal_registered', method: 'google', ip: null }),
  event(3, { event: 'session_revoked', failureReason: 'revoked_by_admin' }),
  event(2, { success: false, failureReason: 'no_access', email: 'stranger@seb.example' }),
  event(1, {}),
];

beforeEach(() => {
  resetApiForTests();
  installAdapter((sent) => (sent.path === '/api/v1/tenant/security-log' ? { status: 200, data: { items: EVENTS, total: EVENTS.length } } : { status: 404, data: { code: 'not_found', detail: '' } }), { me: admin });
});

describe('the security log', () => {
  it('shows a refused sign-in as a refusal, with the reason in words', async () => {
    renderWith(<SecurityLogScreen />);
    const rows = await screen.findAllByText(/@seb\.example/);
    expect(rows).toHaveLength(5);
    const refused = rows[3]!.closest('[data-event]') as HTMLElement;
    expect(refused).toHaveAttribute('data-success', 'false');
    expect(within(refused).getByText('Sign-in refused')).toBeInTheDocument();
    expect(within(refused).getByText('No role in Compliance Watch')).toBeInTheDocument();
    expect(within(refused).getByText('Entra ID')).toBeInTheDocument();
    const signedIn = rows[4]!.closest('[data-event]') as HTMLElement;
    expect(within(signedIn).getByText('Signed in')).toBeInTheDocument();
  });

  it('names machine identities, feed reads and ended sessions, and no passkey or key', async () => {
    renderWith(<SecurityLogScreen />);
    expect(await screen.findByText('Calendar feed read')).toBeInTheDocument();
    expect(screen.getByText('Private feed address')).toBeInTheDocument();
    expect(screen.getByText('Machine identity registered')).toBeInTheDocument();
    expect(screen.getByText('Google workload identity')).toBeInTheDocument();
    expect(screen.getByText('Session ended')).toBeInTheDocument();
    expect(screen.getByText('Ended by an administrator')).toBeInTheDocument();
    expect(screen.queryByText(/passkey|api key/i)).toBeNull();
    expect(screen.getByText(/Sign-ins, refusals, confirmations, ended sessions and machine identities/)).toBeInTheDocument();
  });
});
