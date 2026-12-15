import { describe, expect, it } from 'vitest';

import { createT } from '@/shared/i18n';
import { humaniseKey } from '@/shared/utils/format';

import {
  loginMethodText,
  loginReasonText,
  presentLoginEvent,
  presentMember,
  presentPermissions,
  presentRole,
} from './members-presentation';

const t = createT('en');
const roles = [
  { key: 'compliance_officer', kind: 'system', label: 'Compliance officer' },
  { key: 'reader', kind: 'system', label: 'Reader' },
];

describe('presentMember', () => {
  it('shows the role labels from the rows as information pills, then the status', () => {
    expect(presentMember({ status: 'invited', roles, platformStaff: false }, t).map((p) => [p.label, p.tone, p.order])).toEqual([
      ['Compliance officer', 'information', 10],
      ['Reader', 'information', 11],
      ['Awaiting enrolment', 'warning', 50],
    ]);
  });

  it('marks a deactivated member as a neutral fact and an active one with nothing', () => {
    expect(presentMember({ status: 'deactivated', roles: [], platformStaff: false }, t)).toEqual([{ key: 'status:deactivated', label: 'Deactivated', tone: 'information', order: 50 }]);
    expect(presentMember({ status: 'active', roles: [], platformStaff: false }, t)).toEqual([]);
    expect(presentMember({ status: 'later' as 'active', roles: [], platformStaff: false }, t)).toEqual([]);
  });

  it('marks a member who is platform staff too, first, as a notice', () => {
    expect(presentMember({ status: 'active', roles: [roles[1]!], platformStaff: true }, t).map((p) => [p.label, p.tone])).toEqual([
      ['Platform staff', 'notice'],
      ['Reader', 'information'],
    ]);
  });
});

describe('presentRole and presentPermissions', () => {
  it('flags a system role as a neutral fact', () => {
    expect(presentRole({ isSystem: true }, t)).toEqual([{ key: 'role:system', label: 'System role', tone: 'information', order: 5 }]);
    expect(presentRole({ isSystem: false }, t)).toEqual([]);
  });

  it('renders permissions as their grant name in plain words', () => {
    expect(presentPermissions(['cases.signoff', 'library_vocab.manage']).map((p) => [p.label, p.tone, p.order])).toEqual([
      ['cases signoff', 'information', 10],
      ['library vocab manage', 'information', 11],
    ]);
    expect(humaniseKey('search:read')).toBe('search read');
  });
});

describe('the security log as the API writes it', () => {
  it('labels a sign-in by whether it succeeded, since both come under one event key', () => {
    expect(presentLoginEvent({ event: 'sign_in', success: true }, t)).toEqual([{ key: 'event:sign_in', label: 'Signed in', tone: 'positive', order: 5 }]);
    expect(presentLoginEvent({ event: 'sign_in', success: false }, t)).toEqual([{ key: 'event:sign_in', label: 'Sign-in refused', tone: 'negative', order: 5 }]);
    expect(presentLoginEvent({ event: 'step_up', success: true }, t)[0]).toMatchObject({ label: 'Confirmed with a fresh sign-in', tone: 'information' });
    expect(presentLoginEvent({ event: 'step_up', success: false }, t)[0]).toMatchObject({ label: 'Confirmation failed', tone: 'negative' });
  });

  it('labels the session, machine identity and feed events', () => {
    expect(presentLoginEvent({ event: 'session_revoked', success: true }, t)[0]).toMatchObject({ label: 'Session ended', tone: 'information' });
    expect(presentLoginEvent({ event: 'principal_registered', success: true }, t)[0]).toMatchObject({ label: 'Machine identity registered', tone: 'information' });
    expect(presentLoginEvent({ event: 'principal_revoked', success: true }, t)[0]).toMatchObject({ label: 'Machine identity revoked', tone: 'information' });
    expect(presentLoginEvent({ event: 'credential_rate_limited', success: false }, t)[0]).toMatchObject({ label: 'Credential over its rate', tone: 'warning' });
    expect(presentLoginEvent({ event: 'feed_used', success: true }, t)[0]).toMatchObject({ label: 'Calendar feed read', tone: 'information' });
  });

  it('knows no passkey, code, key or token event any more, and still shows one it does not know', () => {
    expect(presentLoginEvent({ event: 'enrolled', success: true }, t)[0]).toMatchObject({ label: 'enrolled', tone: 'information' });
    expect(presentLoginEvent({ event: 'key_created', success: true }, t)[0]).toMatchObject({ label: 'key created', tone: 'information' });
    expect(presentLoginEvent({ event: 'ip_blocked', success: false }, t)[0]).toMatchObject({ label: 'ip blocked', tone: 'negative' });
  });

  it('names how the caller proved who it was', () => {
    expect(loginMethodText('entra', t)).toBe('Entra ID');
    expect(loginMethodText('google', t)).toBe('Google workload identity');
    expect(loginMethodText('workload', t)).toBe('Workload identity');
    // The API files a calendar feed read under api_key; the edition has no API keys.
    expect(loginMethodText('api_key', t)).toBe('Private feed address');
    expect(loginMethodText('passkey', t)).toBe('passkey');
  });

  it('says why in words, and shows a reason it does not know as written', () => {
    expect(loginReasonText('no_access', t)).toBe('No role in Compliance Watch');
    expect(loginReasonText('step_up_failed', t)).toBe('The fresh sign-in did not meet the requirement');
    expect(loginReasonText('revoked', t)).toBe('Ended by the person');
    expect(loginReasonText('revoked_by_admin', t)).toBe('Ended by an administrator');
    expect(loginReasonText('member_deactivated', t)).toBe('The person was removed');
    expect(loginReasonText('over 60 a minute', t)).toBe('over 60 a minute');
  });
});
