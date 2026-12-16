import { byOrder, type PresentedPill } from '@/features/shared/presentation-types';
import { principalStateTone, slotTone, type PrincipalStateKind } from '@/features/shared/tone-by-kind';
import type { MessageKey, Translate } from '@/shared/i18n';
import type { components } from '@/types/api.generated';
import { humaniseKey } from '@/shared/utils/format';
import { problemFrom } from '@/shared/utils/problem';

// Machine principals (docs/seb/SPEC.md 4.2, ID-10 as amended): the Google service account
// or Entra ID application an agent, or an agent access entry, calls with. A principal holds
// scopes and never a secret, so nothing here is shown once or hidden: the subject is the
// identity's own public name. Every tone comes from the record's facts, never a person.

export type Principal = components['schemas']['AgentPrincipalOut'];

/** Who issues the tokens, as the API takes it: a Google service account or an Entra ID application. */
export const PRINCIPAL_ISSUERS = ['google', 'entra'] as const;
export type PrincipalIssuer = (typeof PRINCIPAL_ISSUERS)[number];

export const ISSUER_KEY = {
  google: 'principal.issuer.google',
  entra: 'principal.issuer.entra',
} as const satisfies Record<PrincipalIssuer, MessageKey>;

/** What the subject is for each issuer: the field's label. */
export const SUBJECT_KEY = {
  google: 'principal.subject.google',
  entra: 'principal.subject.entra',
} as const satisfies Record<PrincipalIssuer, MessageKey>;

const STATE_KEY = {
  active: 'principal.state.active',
  never_used: 'principal.state.neverUsed',
  revoked: 'principal.state.revoked',
} as const satisfies Record<PrincipalStateKind, MessageKey>;

const ORDER = { state: 0, agent: 1, issuer: 2, scopes: 3 } as const;

function isIssuer(value: string): value is PrincipalIssuer {
  return (PRINCIPAL_ISSUERS as readonly string[]).includes(value);
}

export function principalState(principal: Pick<Principal, 'revokedAt' | 'lastUsedAt'>): PrincipalStateKind {
  if (principal.revokedAt !== null) return 'revoked';
  return principal.lastUsedAt === null ? 'never_used' : 'active';
}

/**
 * Its state, the agent it runs as (everything it writes is recorded as that agent, AGT-01),
 * who issues its tokens, then its scopes. An agent access entry's principal runs as no agent.
 */
export function presentPrincipal(principal: Principal, t: Translate): PresentedPill[] {
  const state = principalState(principal);
  const pills: PresentedPill[] = [{ key: `state:${state}`, label: t(STATE_KEY[state]), tone: principalStateTone[state], order: ORDER.state }];
  if (principal.agent !== null) pills.push({ key: `agent:${principal.agent}`, label: principal.agent, tone: slotTone.agentVersion, order: ORDER.agent });
  if (isIssuer(principal.issuer)) pills.push({ key: `issuer:${principal.issuer}`, label: t(ISSUER_KEY[principal.issuer]), tone: slotTone.principalIssuer, order: ORDER.issuer });
  principal.scopes.forEach((scope, i) => pills.push({ key: `scope:${scope}`, label: humaniseKey(scope), tone: slotTone.apiScope, order: ORDER.scopes + i }));
  return pills.sort(byOrder);
}

/** The latest call of any of them, or null when none has called yet. */
export function lastUsedOf(principals: readonly Pick<Principal, 'lastUsedAt'>[]): string | null {
  return principals.reduce<string | null>((latest, p) => (p.lastUsedAt !== null && (latest === null || p.lastUsedAt > latest) ? p.lastUsedAt : latest), null);
}

// Every refusal the register and revoke routes answer, read from its code, never its detail.
const REFUSAL_KEY = {
  duplicate_key: 'principal.refusal.duplicate',
  scope_not_for_kind: 'principal.refusal.scopeNotForKind',
  scopes_required: 'principal.refusal.scopesRequired',
  name_required: 'principal.refusal.nameRequired',
  agent_inactive: 'principal.refusal.agentInactive',
  invalid_transition: 'principal.refusal.invalidTransition',
  step_up_required: 'problem.stepUpCancelled',
} as const satisfies Record<string, MessageKey>;

/** The permission the API names when an identity belongs to one of the library team's agents. */
const LIBRARY_TEAM_PERMISSION = 'agent_definitions.manage';

/**
 * The sentence each refusal code renders in place, for `ProblemAlert`'s `codes`.
 * A 403 for an agent of the library team is said in words: the identity is theirs
 * to give and to take, whatever else the person may manage.
 */
export function principalRefusals(t: Translate, error?: unknown): Record<string, string> {
  const refusals: Record<string, string> = Object.fromEntries(Object.entries(REFUSAL_KEY).map(([code, key]) => [code, t(key)]));
  if (problemFrom(error)?.requiredPermission === LIBRARY_TEAM_PERMISSION) refusals.permission_denied = t('principal.refusal.libraryTeamAgent');
  return refusals;
}
