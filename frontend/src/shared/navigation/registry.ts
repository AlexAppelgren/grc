import type { MessageKey } from '@/shared/i18n';

// The one typed navigation registry (playbook 6.2). Pure TypeScript, no
// React: sidebar, tab bar, More sheet, command palette, the client gate and the
// Playwright role-matrix spec all derive from it. Nothing here checks a role
// name: a destination is visible iff the user's permission list unlocks it.
// The server's structured 403 remains the enforcer.

export type Surface = 'tenant' | 'console';
export type NavGroup = 'primary' | 'secondary' | 'admin' | 'account' | 'crossing';

export interface Destination {
  id: string;
  href: string;
  labelKey: MessageKey;
  /** A tab's label when `labelKey` is longer than one word; the rail and the More sheet keep `labelKey`. */
  shortLabelKey?: MessageKey;
  surface: Surface;
  /** Empty means any signed-in user of that surface. Permission names are PRD section 6. */
  anyOfPermissions: readonly string[];
  /** Present on destinations that sit in the tab bar below 1024 px, lowest first. */
  dockRank?: number;
  group: NavGroup;
  /**
   * A child sits under its parent's screen (Admin's tab bar, the who panel's
   * account links) and never in the rail or the dock. `account` is a virtual
   * parent: the who panel lists its children.
   */
  parent?: string;
}

export const ACCOUNT_PARENT = 'account';

const TENANT_ADMIN_PERMISSIONS = [
  'members.manage',
  'roles.manage',
  'security.manage',
  'vocab.manage',
  'workflow.manage',
  'agents.manage',
  // A compliance officer may hold nothing but these two and still needs the
  // way in to the footprint screen (FP-01, FP-02).
  'footprint.request',
  'footprint.approve',
  // Every system role holds audit.read (PRD section 6), so every member
  // reaches Admin for the audit log and the organisation profile (AUD-01).
  'audit.read',
  // The product team triages what people send from the feedback button (FBK-03).
  'feedback.manage',
] as const;

// Seeing the footprint is enough to request a change or to approve one; the
// chips are editable only with `footprint.request`, and the screen says so.
const FOOTPRINT_PERMISSIONS = ['footprint.request', 'footprint.approve'] as const;

export const destinations: readonly Destination[] = [
  { id: 'today', href: '/', labelKey: 'nav.today', surface: 'tenant', anyOfPermissions: [], dockRank: 1, group: 'primary' },
  { id: 'watch', href: '/watch', labelKey: 'nav.watch', surface: 'tenant', anyOfPermissions: ['watch.read'], dockRank: 2, group: 'primary' },
  { id: 'inventory', href: '/inventory', labelKey: 'nav.inventory', surface: 'tenant', anyOfPermissions: ['library.read'], dockRank: 3, group: 'primary' },
  // c8-ui-mywork (HOM-05): any member, in the secondary group with no dockRank, since the
  // dock's four are taken; the rail lists it from 1024 px and the More sheet below that.
  { id: 'my-work', href: '/work', labelKey: 'nav.myWork', surface: 'tenant', anyOfPermissions: [], group: 'secondary' },
  { id: 'roadmap', href: '/roadmap', labelKey: 'nav.roadmap', surface: 'tenant', anyOfPermissions: ['roadmap.read'], group: 'secondary' },
  // c8-ui-gaps-risk: the bank's gaps across the register (REG-03).
  { id: 'gaps', href: '/gaps', labelKey: 'nav.gaps', surface: 'tenant', anyOfPermissions: ['register.read'], group: 'secondary' },
  // What applies (REG-01, FP-05): one company at a time, what its licences and the bank's
  // scope bring in, decided in one go; directly after Gaps, under the same grant.
  { id: 'applies', href: '/applies', labelKey: 'nav.applies', surface: 'tenant', anyOfPermissions: ['register.read'], group: 'secondary' },
  // The organisation's own queue (OWN-03): what its agent found for the regulations it researches
  // itself, waiting for someone here to decide. Only those who may decide open it.
  { id: 'private-records', href: '/private-records', labelKey: 'nav.privateRecords', surface: 'tenant', anyOfPermissions: ['private_records.approve'], group: 'secondary' },
  // The briefing (HOM-02): reached from Today's lead card and the mailed
  // link, never the rail or the More sheet. `parent` names a destination
  // nothing renders children for (only Admin's tab bar and the account parent do),
  // which is what keeps this out of every list while still giving the two
  // /briefing pages one typed permission to gate on, instead of a literal.
  { id: 'briefing', href: '/briefing', labelKey: 'nav.briefing', surface: 'tenant', anyOfPermissions: ['watch.read'], group: 'secondary', parent: 'today' },
  { id: 'ask', href: '/ask', labelKey: 'nav.ask', surface: 'tenant', anyOfPermissions: ['search.use'], dockRank: 4, group: 'primary' },
  { id: 'admin', href: '/admin', labelKey: 'nav.admin', surface: 'tenant', anyOfPermissions: TENANT_ADMIN_PERMISSIONS, group: 'admin' },
  // Admin sections (ADM-03): each gated by its own permission. The
  // organisation profile is readable by any member; the server refuses edits.
  { id: 'admin-organisation', href: '/admin/organisation', labelKey: 'nav.admin.organisation', surface: 'tenant', anyOfPermissions: [], group: 'admin', parent: 'admin' },
  // Each company's licences and what they bring into scope (TEN-02, TEN-07): read as the organisation is, by any member.
  { id: 'admin-licences', href: '/admin/licences', labelKey: 'nav.admin.licences', surface: 'tenant', anyOfPermissions: [], group: 'admin', parent: 'admin' },
  { id: 'admin-members', href: '/admin/members', labelKey: 'nav.admin.members', surface: 'tenant', anyOfPermissions: ['members.manage'], group: 'admin', parent: 'admin' },
  { id: 'admin-roles', href: '/admin/roles', labelKey: 'nav.admin.roles', surface: 'tenant', anyOfPermissions: ['roles.manage'], group: 'admin', parent: 'admin' },
  { id: 'admin-vocabularies', href: '/admin/vocabularies', labelKey: 'nav.admin.vocabularies', surface: 'tenant', anyOfPermissions: ['vocab.manage'], group: 'admin', parent: 'admin' },
  { id: 'admin-footprint', href: '/admin/footprint', labelKey: 'nav.admin.footprint', surface: 'tenant', anyOfPermissions: FOOTPRINT_PERMISSIONS, group: 'admin', parent: 'admin' },
  { id: 'admin-security-log', href: '/admin/security-log', labelKey: 'nav.admin.securityLog', surface: 'tenant', anyOfPermissions: ['security.manage'], group: 'admin', parent: 'admin' },
  { id: 'admin-audit-log', href: '/admin/audit-log', labelKey: 'nav.admin.auditLog', surface: 'tenant', anyOfPermissions: ['audit.read'], group: 'admin', parent: 'admin' },
  // Agents (c11-fe-admin-agents, AGT-03, AGT-04): bleqq's watch reads under watch.read, so every
  // member reaches it; the controls on the page are drawn only for agents.manage (ruling 6).
  { id: 'admin-agents', href: '/admin/agents', labelKey: 'nav.admin.agents', surface: 'tenant', anyOfPermissions: ['watch.read'], group: 'admin', parent: 'admin' },
  // Feedback triage (FBK-03): the product team answers what people sent and decides its status.
  { id: 'admin-feedback', href: '/admin/feedback', labelKey: 'nav.admin.feedback', surface: 'tenant', anyOfPermissions: ['feedback.manage'], group: 'admin', parent: 'admin' },
  { id: 'admin-ai-log', href: '/admin/ai-log', labelKey: 'nav.admin.aiLog', surface: 'tenant', anyOfPermissions: ['ai_log.read'], group: 'admin', parent: 'admin' },
  // The bank's workflow policy (COL-02, TEN-01): its own section, gated by
  // workflow.manage rather than by the organisation profile's grants.
  { id: 'admin-workflow', href: '/admin/workflow', labelKey: 'nav.admin.workflow', surface: 'tenant', anyOfPermissions: ['workflow.manage'], group: 'admin', parent: 'admin' },
  // c11-fe-admin-security
  { id: 'admin-security', href: '/admin/security', labelKey: 'nav.admin.security', surface: 'tenant', anyOfPermissions: ['security.manage'], group: 'admin', parent: 'admin' },
  // acc-fe-admin (ACC-01, ACC-03, ACC-08): Agents' Access page, a tab beside Agents in Admin's
  // tab bar (ADMIN_GROUPS). An entry exposes its identities and log, so reading needs the grant too.
  { id: 'admin-agents-access', href: '/admin/agents/access', labelKey: 'nav.admin.agentsAccess', surface: 'tenant', anyOfPermissions: ['agent_access.manage'], group: 'admin', parent: 'admin-agents' },
  // Account: any signed-in person, from the who panel.
  // The person's own notification inbox (COL-02), first in the account group; its unread count
  // comes from GET /me (c10-fe-notifications).
  { id: 'notifications', href: '/notifications', labelKey: 'nav.notifications', surface: 'tenant', anyOfPermissions: [], group: 'account', parent: ACCOUNT_PARENT },
  // A person's own absence with a delegate (TEN-04, c10-fe-prefs-and-ooo).
  { id: 'me-out-of-office', href: '/me/out-of-office', labelKey: 'nav.me.outOfOffice', surface: 'tenant', anyOfPermissions: [], group: 'account', parent: ACCOUNT_PARENT },
  // What the person sent from the feedback button and the team's answers (FBK-02).
  { id: 'me-feedback', href: '/me/feedback', labelKey: 'nav.me.feedback', surface: 'tenant', anyOfPermissions: ['feedback.create'], group: 'account', parent: ACCOUNT_PARENT },
  { id: 'me-sessions', href: '/me/sessions', labelKey: 'nav.me.sessions', surface: 'tenant', anyOfPermissions: [], group: 'account', parent: ACCOUNT_PARENT },
  // A person's own calendar feeds (HOM-04): the grant the roadmap itself
  // needs, because a feed is the roadmap in another app.
  { id: 'me-calendar-feeds', href: '/me/calendar-feeds', labelKey: 'nav.me.calendarFeeds', surface: 'tenant', anyOfPermissions: ['roadmap.read'], group: 'account', parent: ACCOUNT_PARENT },
  // The platform console (ADM-02): a destination joins with its page, so none
  // renders "coming soon". The queue takes rank 1 with its page (chunk 4),
  // sources with theirs (chunk 5).
  { id: 'console-queue', href: '/console/queue', labelKey: 'nav.console.queue', surface: 'console', anyOfPermissions: ['proposals.review'], dockRank: 1, group: 'primary' },
  { id: 'console-vocabularies', href: '/console/vocabularies', labelKey: 'nav.console.vocabularies', surface: 'console', anyOfPermissions: ['library_vocab.manage'], dockRank: 2, group: 'primary' },
  // Chunk 5. A library editor settles a change's facts and reads the source
  // registry. Change facts and Agent identities take no dock rank, so the
  // phone's tab bar keeps the shape the console card draws and they sit in More.
  { id: 'console-change-facts', href: '/console/change-facts', labelKey: 'nav.console.changeFacts', surface: 'console', anyOfPermissions: ['proposals.review'], group: 'primary' },
  { id: 'console-sources', href: '/console/sources', labelKey: 'nav.console.sources', surface: 'console', anyOfPermissions: ['sources.manage'], dockRank: 4, group: 'primary' },
  // The identities the agents call with (SPEC 4.2): the API reads and registers them under
  // agents.manage, and the agent picker reads the definitions under agent_definitions.manage.
  { id: 'console-agent-identities', href: '/console/agent-identities', labelKey: 'nav.console.agentIdentities', surface: 'console', anyOfPermissions: ['agents.manage'], group: 'primary' },
  // Agent definitions (c11-fe-console-agents, AGT-03): the platform admin's.
  { id: 'console-agents', href: '/console/agents', labelKey: 'nav.console.agents', surface: 'console', anyOfPermissions: ['agent_definitions.manage'], group: 'primary' },
  // The search evaluation set (SRC-05): the library editor's, beside Sources.
  { id: 'console-evaluation', href: '/console/evaluation', labelKey: 'nav.console.evaluation', surface: 'console', anyOfPermissions: ['eval.manage'], group: 'primary' },
  // System health (ADM-02): whether the worker keeps up, and the events it gave up. The
  // platform admin's, last in the rail: it is read when something looks wrong.
  { id: 'console-system-health', href: '/console/system-health', labelKey: 'nav.console.systemHealth', surface: 'console', anyOfPermissions: ['system.health'], group: 'primary' },
];

// Admin's tab bar (D-137): a row of groups, then the pages of the current group. Every admin
// page sits in exactly one group (registry.test.ts holds that), Agents' Access page included.
export interface AdminGroup {
  id: string;
  labelKey: MessageKey;
  pages: readonly string[];
}

export const ADMIN_GROUPS: readonly AdminGroup[] = [
  { id: 'people', labelKey: 'admin.group.people', pages: ['admin-members', 'admin-roles', 'admin-feedback'] },
  { id: 'organisation', labelKey: 'admin.group.organisation', pages: ['admin-organisation', 'admin-licences', 'admin-footprint', 'admin-vocabularies', 'admin-workflow'] },
  { id: 'agents', labelKey: 'admin.group.agents', pages: ['admin-agents', 'admin-agents-access'] },
  { id: 'security', labelKey: 'admin.group.security', pages: ['admin-security'] },
  { id: 'logs', labelKey: 'admin.group.logs', pages: ['admin-audit-log', 'admin-security-log', 'admin-ai-log'] },
];

/** The admin groups with the pages the permission list unlocks, in order; a group with none is left out. */
export function adminGroups(permissions: readonly string[]): { id: string; labelKey: MessageKey; pages: Destination[] }[] {
  return ADMIN_GROUPS.map((group) => ({
    ...group,
    pages: group.pages.map((id) => findDestination(id)).filter((d): d is Destination => d !== undefined && unlocks(d.anyOfPermissions, permissions)),
  })).filter((group) => group.pages.length > 0);
}

/** The admin page a path is on: the matching page with the longest href, so /admin/agents/access is Access, not Agents. */
export function currentAdminPage(pages: readonly Destination[], pathname: string): Destination | undefined {
  return pages.filter((d) => isCurrent(d, pathname)).sort((a, b) => b.href.length - a.href.length)[0];
}

/** The console's landing: it sends each person on to the first console destination they may open. */
export const CONSOLE_HOME = '/console';

/**
 * A person's own surface, read from what they hold and never from a role name.
 * SEB edition: one organisation, and Entra ID app roles set both the
 * organisation's roles and the library team's, so one session can hold both.
 * Someone who holds only library roles works in the console; everyone else
 * works in the organisation. Before a session exists it is the organisation's,
 * whose gate sends the visitor to sign in.
 */
export function surfaceOf(me: { roles: readonly unknown[]; platformRoles: readonly unknown[] } | null): Surface {
  return me !== null && me.roles.length === 0 && me.platformRoles.length > 0 ? 'console' : 'tenant';
}

/** Where sign-in and the logo take a person: Today, or the console. */
export function homeOf(me: { roles: readonly unknown[]; platformRoles: readonly unknown[] } | null): string {
  return surfaceOf(me) === 'console' ? CONSOLE_HOME : '/';
}

// The way across between the organisation's app and the library console. One session can hold
// roles of both (SEB edition), and some console pages answer to a grant an organisation admin
// holds (Agent identities, agents.manage). Neither link is in `destinations`: no page gates on
// them and no tab bar ranks them.
const LIBRARY_CONSOLE: Destination = { id: 'library-console', href: CONSOLE_HOME, labelKey: 'nav.libraryConsole', surface: 'tenant', anyOfPermissions: [], group: 'crossing' };
const BACK_TO_TODAY: Destination = { id: 'back-to-today', href: '/', labelKey: 'nav.backToToday', surface: 'console', anyOfPermissions: [], group: 'crossing' };

/**
 * The link from one surface to the other, last in the rail and in More. In the organisation's
 * app: the console, for a person whose permissions open any console page. In the console: back
 * to Today, for a person whose own surface is the organisation's. Someone who holds only library
 * roles has nowhere to go back to and gets none.
 */
export function crossingDestinations(surface: Surface, permissions: readonly string[], me: Parameters<typeof surfaceOf>[0]): Destination[] {
  if (surface === 'tenant') return visibleDestinations('console', permissions).length > 0 ? [LIBRARY_CONSOLE] : [];
  return me !== null && surfaceOf(me) === 'tenant' ? [BACK_TO_TODAY] : [];
}

export function unlocks(anyOfPermissions: readonly string[], permissions: readonly string[]): boolean {
  if (anyOfPermissions.length === 0) return true;
  return anyOfPermissions.some((permission) => permissions.includes(permission));
}

/** Top-level destinations of a surface the permission list unlocks: the rail and the More menu. */
export function visibleDestinations(surface: Surface, permissions: readonly string[]): Destination[] {
  return destinations.filter((d) => d.surface === surface && d.parent === undefined && unlocks(d.anyOfPermissions, permissions));
}

/** Children of a destination (or of the virtual `account` parent) the permission list unlocks. */
export function childDestinations(parent: string, permissions: readonly string[]): Destination[] {
  return destinations.filter((d) => d.parent === parent && unlocks(d.anyOfPermissions, permissions));
}

export function dockDestinations(surface: Surface, permissions: readonly string[]): Destination[] {
  return visibleDestinations(surface, permissions)
    .filter((d) => d.dockRank !== undefined)
    .sort((a, b) => (a.dockRank ?? 0) - (b.dockRank ?? 0));
}

/** The visible destinations that are not tabs: the More sheet lists them above the account. */
export function moreDestinations(surface: Surface, permissions: readonly string[]): Destination[] {
  const dock = dockDestinations(surface, permissions);
  return visibleDestinations(surface, permissions).filter((d) => !dock.includes(d));
}

/** Whether the current page is reached through More: a More destination (or one of its children) or an account page. */
export function isInMore(surface: Surface, permissions: readonly string[], pathname: string): boolean {
  return [...moreDestinations(surface, permissions), ...childDestinations(ACCOUNT_PARENT, permissions)].some((d) => isCurrent(d, pathname));
}

export function isCurrent(destination: Destination, pathname: string): boolean {
  if (destination.href === '/') return pathname === '/';
  return pathname === destination.href || pathname.startsWith(`${destination.href}/`);
}

export function findDestination(id: string): Destination | undefined {
  return destinations.find((d) => d.id === id);
}
