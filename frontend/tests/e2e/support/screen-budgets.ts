import { destinations, type Destination } from '@/shared/navigation/registry';

// The screen budgets of NFR-02 (playbook 10, CLAUDE.md section 6): every
// registered destination reaches real data within its budget, measured from a
// client-side navigation by support/screen-timing.ts. No screen carries a
// "data loaded" marker, so each row names the destination's own real-data
// locator: a CSS selector for an element the screen draws only from its API
// answer. A list the seed may leave empty, or another journey may empty,
// accepts the empty state too, which is also an answer and never a skeleton.
// A destination joins the registry with its row here; the completeness check
// in shared.journey.spec.ts fails until it does.

/** The budget of a screen with no row of its own that says otherwise (CLAUDE.md section 6). */
export const DEFAULT_SCREEN_BUDGET_MS = 500;

export interface ScreenBudget {
  /** A CSS selector for the destination's real data, never its skeleton or its heading. */
  ready: string;
  /** Milliseconds from navigation to `ready`; the default when absent. */
  budgetMs?: number;
  /** The path a destination that opens another page lands on for the bank's administrator who measures it; its own href when absent. */
  lands?: string;
}

const OR_EMPTY = ', [data-empty-state]';

export const SCREEN_BUDGETS: Readonly<Record<string, ScreenBudget>> = {
  today: { ready: '[data-lead-card]' },
  watch: { ready: '[data-change-rows] [data-change]' },
  inventory: { ready: '[data-obligation-rows] [data-obligation]' },
  roadmap: { ready: '[data-roadmap-card]' },
  // c8-ui-gaps-risk: the bank's gaps, which another journey may close or accept.
  gaps: { ready: `[data-gap-rows] [data-gap]${OR_EMPTY}` },
  // What applies: the chosen company's regulations, or the empty state once everything is
  // decided (REG-S22 decides some), or the line for a company the register offers nothing for.
  applies: { ready: `[data-regulations] [data-regulation], [data-nothing-offered]${OR_EMPTY}` },
  // c8-ui-mywork: the caller's own work, which may be empty for a person who owns nothing.
  'my-work': { ready: `[data-work-section] [data-work-item]${OR_EMPTY}` },
  briefing: { ready: `[data-lead-card], [data-brief-item]${OR_EMPTY}` },
  // At rest Ask asks nothing of the ask route (the question stays out of the
  // URL); it is ready when the permission gate has read the session and the
  // start panel is drawn. Search lives in the inventory's row (D-104).
  ask: { ready: '[data-ask-start]' },
  // /admin opens the first page of its tab bar (D-137): Members, for the administrator who measures it.
  admin: { ready: '[data-members-list] [data-member-id]', lands: '/admin/members' },
  'admin-organisation': { ready: '[data-onboarding] [data-step]' },
  // Each legal entity's card, drawn once the units are read.
  'admin-licences': { ready: '[data-licences-page] [data-company]' },
  'admin-members': { ready: '[data-members-list] [data-member-id]' },
  'admin-roles': { ready: '[data-roles-list] [data-role-key]' },
  'admin-vocabularies': { ready: '[data-vocabulary-lists] [data-vocabulary-list]' },
  'admin-footprint': { ready: '[data-footprint-dimensions] [data-dimension]' },
  'admin-security-log': { ready: '[data-security-log] [data-event]' },
  // c11-fe-admin-security: the session limits form, drawn once the bank's policy is read.
  'admin-security': { ready: '[data-session-policy]' },
  'admin-audit-log': { ready: '[data-audit-log] [data-audit-row]' },
  'admin-ai-log': { ready: `[data-ai-log] [data-ai-row]${OR_EMPTY}` },
  // c11-fe-admin-agents: what bleqq watches, read by every member; the seed may publish none.
  'admin-agents': { ready: `[data-platform-watch] [data-platform-agent]${OR_EMPTY}` },
  'admin-workflow': { ready: '[data-workflow-form] [data-workflow-field]' },
  // The feedback people sent, which the seed may leave empty.
  'admin-feedback': { ready: `[data-feedback-triage] [data-feedback-id]${OR_EMPTY}` },
  // The seed may hold no notification for the reader measured: the empty inbox is an answer too.
  notifications: { ready: `[data-notifications-list] [data-notification-id]${OR_EMPTY}` },
  // acc-fe-admin
  'admin-agents-access': { ready: `[data-access-list] [data-entry-id]${OR_EMPTY}` },
  'me-sessions': { ready: '[data-session-id]' },
  // r2-perf: the row c10-fe-prefs-and-ooo registered its destination without. The
  // screen answers with the away panel or, for a member at work, the form.
  'me-out-of-office': { ready: '[data-away], [data-out-of-office-form]' },
  'me-calendar-feeds': { ready: `[data-feeds-list] [data-feed-id]${OR_EMPTY}` },
  // The person's own feedback, none until they send some.
  'me-feedback': { ready: `[data-my-feedback] [data-feedback-id]${OR_EMPTY}` },
  // The private proposals waiting for a second person, none once every one is decided.
  'private-records': { ready: `[data-private-proposals] [data-private-proposal-id]${OR_EMPTY}` },
  'console-queue': { ready: `[data-proposal-rows] [data-proposal-id]${OR_EMPTY}` },
  'console-vocabularies': { ready: '[data-vocabulary-lists] [data-vocabulary-list]' },
  'console-change-facts': { ready: `[data-change-facts-list] [data-change-id]${OR_EMPTY}` },
  'console-sources': { ready: '[data-sources-list] [data-source-id]' },
  'console-agent-identities': { ready: `[data-principals-list] [data-principal-id]${OR_EMPTY}` },
  'console-agents': { ready: `[data-agent-definitions] [data-agent-definition]${OR_EMPTY}` },
  'console-evaluation': { ready: `[data-eval-questions] [data-question-key]${OR_EMPTY}` },
  // The scheduled jobs the worker reports, drawn once system health is read.
  'console-system-health': { ready: '[data-jobs]' },
};

/**
 * What keeps the table and the registry in step: a tenant or console
 * destination with no row, or a row with no destination.
 */
export function budgetGaps(): string[] {
  const ids = new Set(destinations.map((d) => d.id));
  return [
    ...[...ids].filter((id) => !(id in SCREEN_BUDGETS)).map((id) => `destination "${id}" has no screen budget`),
    ...Object.keys(SCREEN_BUDGETS)
      .filter((id) => !ids.has(id))
      .map((id) => `screen budget "${id}" names no registered destination`),
  ];
}

export function budgetOf(destination: Destination): Required<ScreenBudget> {
  const row = SCREEN_BUDGETS[destination.id];
  if (row === undefined) throw new Error(`screen budgets: destination "${destination.id}" has no row in support/screen-budgets.ts`);
  return { ready: row.ready, budgetMs: row.budgetMs ?? DEFAULT_SCREEN_BUDGET_MS, lands: row.lands ?? destination.href };
}
