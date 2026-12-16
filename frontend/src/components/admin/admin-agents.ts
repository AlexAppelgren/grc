import { useQuery, type UseQueryResult } from '@tanstack/react-query';

import { definitionName } from '@/features/agents/agents-presentation';
import { getAgentBudget, listPlatformWatch, listTenantAgents } from '@/features/agents/api';
import type { AgentBudget, PlatformWatchPage, TenantAgent, TenantAgentPage } from '@/features/agents/types';
import type { Market } from '@/features/footprint/types';
import { everyPage } from '@/features/shared/pages';
import { localeTags, type Locale, type MessageKey, type Translate } from '@/shared/i18n';

// What the panels of /admin/agents share (design/screens/admin-agents.html):
// their query keys, how a refusal reads from its `code`, the spend meter's
// figure, when an agent next runs and the order its markets are offered in.
// The agents feature is only imported here, never edited (R2 plan).

export const bankAgentKeys = {
  all: ['tenant', 'agents'] as const,
  list: ['tenant', 'agents', 'list'] as const,
  platform: ['tenant', 'agents', 'platform'] as const,
  budget: ['tenant', 'agents', 'budget'] as const,
  requests: ['tenant', 'agents', 'requests'] as const,
};

/** The organisation's own agents, every one: the panel lists them all and offers what none of them takes yet. */
export function useBankAgents(enabled: boolean): UseQueryResult<TenantAgentPage> {
  return useQuery({ queryKey: bankAgentKeys.list, queryFn: () => everyPage(listTenantAgents), enabled });
}

/** Everything the library's agents watch, every page: the watch panel lists it and our agents' panel reads its keys. */
export function usePlatformWatch(): UseQueryResult<PlatformWatchPage> {
  return useQuery({ queryKey: bankAgentKeys.platform, queryFn: () => everyPage(listPlatformWatch) });
}

export function useBankBudget(enabled: boolean): UseQueryResult<AgentBudget> {
  return useQuery({ queryKey: bankAgentKeys.budget, queryFn: getAgentBudget, enabled });
}


// Every refusal the agent routes answer, read from its code, never its detail.
const REFUSAL_KEY = {
  above_plan_limit: 'adminAgents.refusal.abovePlanLimit',
  unknown_key: 'adminAgents.refusal.unknownKey',
  duplicate_key: 'adminAgents.refusal.duplicateKey',
  no_tenant_agent: 'adminAgents.refusal.noTenantAgent',
  plan_limit_reached: 'adminAgents.refusal.planLimitReached',
  budget_cap_reached: 'adminAgents.refusal.budgetCapReached',
  budget_cap_required: 'adminAgents.refusal.budgetCapRequired',
  agent_paused: 'adminAgents.refusal.agentPaused',
  agent_disabled: 'adminAgents.refusal.agentDisabled',
  feature_off: 'adminAgents.refusal.featureOff',
  run_finished: 'adminAgents.refusal.runFinished',
  step_up_required: 'problem.stepUpCancelled',
} as const satisfies Record<string, MessageKey>;

export type RefusalCode = keyof typeof REFUSAL_KEY;

/** The sentence each refusal code renders in place, for `ProblemAlert`'s `codes`. */
export function refusals(t: Translate): Record<RefusalCode, string> {
  return Object.fromEntries(Object.entries(REFUSAL_KEY).map(([code, key]) => [code, t(key)])) as Record<RefusalCode, string>;
}

// The tenant-scoped definitions bleqq ships, in words, for the agents a bank
// holds. No route lists them to a bank, so the catalog names them.
const BANK_DEFINITIONS = {
  'scope-researcher': { name: 'adminAgents.definition.scopeResearcher.name', what: 'adminAgents.definition.scopeResearcher.what' },
  'tenant-source-watch': { name: 'adminAgents.definition.sourceWatch.name', what: 'adminAgents.definition.sourceWatch.what' },
} as const satisfies Record<string, { name: MessageKey; what: MessageKey }>;

// The ones a bank may add now. tenant-source-watch is retired (D-149): its
// job is scope-researcher's, and the server refuses it with
// `definition_retired`; a bank that holds one keeps it and its history.
export const ADDABLE_DEFINITIONS = ['scope-researcher'] as const;

type BankDefinitionKey = keyof typeof BANK_DEFINITIONS;

function isShipped(agentKey: string): agentKey is BankDefinitionKey {
  return Object.hasOwn(BANK_DEFINITIONS, agentKey);
}

/** A bank's agent is named by its definition: the catalog's words, else its key read as words. */
export function bankAgentName(agentKey: string, t: Translate): string {
  return isShipped(agentKey) ? t(BANK_DEFINITIONS[agentKey].name) : definitionName(agentKey);
}

export function bankAgentWhat(agentKey: string, t: Translate): string | null {
  return isShipped(agentKey) ? t(BANK_DEFINITIONS[agentKey].what) : null;
}

export interface Spend {
  spent: number;
  cap: number | null;
  /** Whole percent of the cap spent, at most 100; null with no cap, so no meter is drawn. */
  percent: number | null;
  reached: boolean;
}

/** The month's spend against the cap. Without a cap there is no meter, never an empty one. */
export function spendOf(budget: Pick<AgentBudget, 'monthlyCap' | 'spentThisMonth'>): Spend {
  const spent = Number(budget.spentThisMonth);
  if (budget.monthlyCap === null) return { spent, cap: null, percent: null, reached: false };
  const cap = Number(budget.monthlyCap);
  const reached = spent >= cap;
  return { spent, cap, percent: reached ? 100 : Math.min(100, Math.round((spent / cap) * 100)), reached };
}

export type NextRun =
  | { kind: 'off' | 'paused' | 'capPaused' | 'aiOff' | 'capReached' | 'manual' | 'unscheduled' }
  | { kind: 'at'; at: string };

/**
 * When an agent next runs, from its own facts and the organisation's: off and
 * paused first, then what holds every agent (the AI switch, the cap), then
 * its cadence. A pause nobody made is the cap's.
 */
export function nextRunOf(agent: Pick<TenantAgent, 'enabled' | 'pausedAt' | 'pausedBy' | 'cadence' | 'nextRunAt'>, org: { aiEnabled: boolean; capReached: boolean }): NextRun {
  if (!agent.enabled) return { kind: 'off' };
  if (agent.pausedAt !== null) return { kind: agent.pausedBy === null ? 'capPaused' : 'paused' };
  if (!org.aiEnabled) return { kind: 'aiOff' };
  if (org.capReached) return { kind: 'capReached' };
  if (agent.cadence === 'manual') return { kind: 'manual' };
  return agent.nextRunAt === null ? { kind: 'unscheduled' } : { kind: 'at', at: agent.nextRunAt };
}

export const NEXT_RUN_KEY = {
  off: 'adminAgents.next.off',
  paused: 'adminAgents.next.paused',
  capPaused: 'adminAgents.next.capPaused',
  aiOff: 'adminAgents.next.aiOff',
  capReached: 'adminAgents.next.capReached',
  manual: 'adminAgents.next.manual',
  unscheduled: 'adminAgents.next.unscheduled',
} as const satisfies Record<Exclude<NextRun['kind'], 'at'>, MessageKey>;

/** The markets an agent may cover: the operating ones first, then the watched ones. */
export function scopeMarkets(markets: readonly Market[]): Market[] {
  return [...markets.filter((m) => m.level === 'operating'), ...markets.filter((m) => m.level === 'watching')];
}

/** A cap as the route takes it: euro with at most two decimals, or null when it is not one. */
export function parseCap(value: string): string | null {
  const trimmed = value.trim().replace(',', '.');
  return /^\d{1,8}(\.\d{1,2})?$/.test(trimmed) ? trimmed : null;
}

/** 1 is Monday and 7 Sunday, as the route counts them. */
export const WEEKDAYS = [1, 2, 3, 4, 5, 6, 7] as const;
export const HOURS = Array.from({ length: 24 }, (_, hour) => hour);

/** A run day in the reader's language: 1 January 2024 was a Monday. */
export function weekdayLabel(weekday: number, locale: Locale): string {
  return new Intl.DateTimeFormat(localeTags[locale], { weekday: 'long', timeZone: 'UTC' }).format(new Date(Date.UTC(2024, 0, weekday)));
}

/** A run hour on the 24-hour clock: 6 is "06:00". */
export function hourLabel(hour: number): string {
  return `${String(hour).padStart(2, '0')}:00`;
}
