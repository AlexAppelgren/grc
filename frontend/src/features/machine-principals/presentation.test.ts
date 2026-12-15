import { AxiosError, AxiosHeaders } from 'axios';
import { describe, expect, it } from 'vitest';

import { lastUsedOf, presentPrincipal, principalRefusals, principalState, type Principal } from '@/features/machine-principals/presentation';
import { createT } from '@/shared/i18n';

const t = createT('en');

const principal = (extra: Partial<Principal> = {}): Principal => ({
  id: 'p1',
  kind: 'agent_access',
  name: 'Order router',
  issuer: 'entra',
  subject: '5f0c2b9e-1d3a-4c8e-9b7f-2a6d4e8c1f00',
  scopes: ['library:read', 'search:read'],
  agent: null,
  createdAt: '2026-09-12T08:00:00Z',
  createdBy: null,
  lastUsedAt: null,
  revokedAt: null,
  ...extra,
});

const labels = (pills: { label: string; tone: string }[]) => pills.map((p) => `${p.label}:${p.tone}`);

describe('machine principal presentation', () => {
  it('reads its state off its own dates: revoked stays revoked, used or not', () => {
    expect(principalState(principal())).toBe('never_used');
    expect(principalState(principal({ lastUsedAt: '2026-09-20T00:00:00Z' }))).toBe('active');
    expect(principalState(principal({ lastUsedAt: '2026-09-20T00:00:00Z', revokedAt: '2026-09-21T00:00:00Z' }))).toBe('revoked');
  });

  it('draws its state, the agent it runs as, its issuer and its scopes, in that order', () => {
    expect(labels(presentPrincipal(principal(), t))).toEqual(['Never used:information', 'Entra ID:information', 'library read:information', 'search read:information']);
    expect(labels(presentPrincipal(principal({ kind: 'agent', agent: 'watch-sweeper', issuer: 'google', scopes: ['agent-runs:write'], lastUsedAt: '2026-09-20T00:00:00Z' }), t))).toEqual([
      'Active:positive',
      'watch-sweeper:brand',
      'Google:information',
      'agent runs write:information',
    ]);
    expect(labels(presentPrincipal(principal({ scopes: [], revokedAt: '2026-09-21T00:00:00Z' }), t))).toEqual(['Revoked:warning', 'Entra ID:information']);
  });

  it('draws no issuer pill for an issuer it does not know, rather than a raw key', () => {
    expect(labels(presentPrincipal(principal({ issuer: 'other', scopes: [] }), t))).toEqual(['Never used:information']);
  });

  it('finds the latest call of any of them', () => {
    expect(lastUsedOf([principal({ lastUsedAt: '2026-09-20T00:00:00Z' }), principal({ lastUsedAt: '2026-09-25T08:41:00Z' }), principal()])).toBe('2026-09-25T08:41:00Z');
    expect(lastUsedOf([])).toBeNull();
  });

  it('words each refusal from its code', () => {
    expect(principalRefusals(t)).toMatchObject({
      duplicate_key: 'That identity is already registered. Revoke it where it is, or use another.',
      step_up_required: 'The action was not confirmed, so nothing changed.',
    });
    expect(principalRefusals(t).permission_denied).toBeUndefined();
  });

  it('says in words that the identity of a library team agent is the library team\'s, and leaves any other 403 to the shared sentence', () => {
    const refused = (requiredPermission: string) =>
      new AxiosError('refused', '403', undefined, undefined, { status: 403, statusText: '', headers: {}, config: { headers: new AxiosHeaders() }, data: { code: 'permission_denied', detail: 'Server words.', requiredPermission } });
    expect(principalRefusals(t, refused('agent_definitions.manage')).permission_denied).toBe('This agent is run by the library team, and only the people who look after the library team’s agents register or revoke its identities. Ask one of them to do this.');
    expect(principalRefusals(t, refused('agents.manage')).permission_denied).toBeUndefined();
  });
});
