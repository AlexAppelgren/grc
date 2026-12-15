import { existsSync } from 'node:fs';
import { join } from 'node:path';

import { describe, expect, it } from 'vitest';

import { catalogs } from '@/shared/i18n/messages';

import {
  ACCOUNT_PARENT,
  ADMIN_GROUPS,
  CONSOLE_HOME,
  adminGroups,
  childDestinations,
  crossingDestinations,
  currentAdminPage,
  destinations,
  dockDestinations,
  findDestination,
  homeOf,
  isCurrent,
  isInMore,
  moreDestinations,
  surfaceOf,
  unlocks,
  visibleDestinations,
} from './registry';

/** Every platform permission (PRD section 6), so a test sees every console destination the registry holds. */
const PLATFORM = ['proposals.review', 'library_vocab.manage', 'sources.manage', 'eval.manage', 'agent_definitions.manage', 'system.health'];

describe('navigation registry (playbook 6.2)', () => {
  it('seeds the prototype destinations on the tenant surface and the console ones', () => {
    expect(visibleDestinations('tenant', ['watch.read', 'library.read', 'roadmap.read', 'search.use', 'vocab.manage']).map((d) => d.id)).toEqual([
      'today',
      'watch',
      'inventory',
      'my-work',
      'roadmap',
      'ask',
      'admin',
    ]);
    // A console destination registers with its page: vocabularies from chunk 4,
    // Change facts and Sources from chunk 5, Evaluation from chunk 7, Agent
    // identities with the SEB edition's machine principals.
    // The queue joins with its own. The SEB edition has no tenants page and no
    // support access: it serves one organisation.
    expect(visibleDestinations('console', PLATFORM).map((d) => d.id)).toEqual([
      'console-queue',
      'console-vocabularies',
      'console-change-facts',
      'console-sources',
      'console-agents',
      'console-evaluation',
      'console-system-health',
    ]);
    // Each console destination answers to the one platform role that holds
    // its permission, so neither platform role sees the other's (ADM-S4).
    expect(visibleDestinations('console', ['library_vocab.manage']).map((d) => d.id)).toEqual(['console-vocabularies']);
    expect(visibleDestinations('console', ['tenants.manage', 'support_access.grant'])).toEqual([]);
    // A library editor reviews the queue, reads the change facts and the
    // sources; the platform admin holds the agent definitions. Neither reaches
    // the other's. Queue and Change facts share proposals.review (chunk4-T14).
    expect(visibleDestinations('console', ['proposals.review']).map((d) => d.id)).toEqual(['console-queue', 'console-change-facts']);
    expect(visibleDestinations('console', ['sources.manage']).map((d) => d.id)).toEqual(['console-sources']);
    expect(visibleDestinations('console', ['agent_definitions.manage']).map((d) => d.id)).toEqual(['console-agents']);
    // The agents' identities answer to the API's own grant for them, agents.manage.
    expect(visibleDestinations('console', ['agents.manage']).map((d) => d.id)).toEqual(['console-agent-identities']);
    expect(visibleDestinations('console', ['eval.manage']).map((d) => d.id)).toEqual(['console-evaluation']);
    // System health answers to its own grant, which only the platform admin holds.
    expect(visibleDestinations('console', ['system.health']).map((d) => d.id)).toEqual(['console-system-health']);
  });

  it('registers a console destination only once its page exists, so none renders "coming soon"', () => {
    for (const d of destinations.filter((entry) => entry.surface === 'console')) {
      expect(existsSync(join(import.meta.dirname, '..', '..', 'app', '(console)', d.href, 'page.tsx')), d.href).toBe(true);
    }
  });

  it('gives someone who holds only library roles the console, and everyone else the organisation', () => {
    const role = { key: 'library_editor' };
    expect(surfaceOf({ roles: [], platformRoles: [role] })).toBe('console');
    expect(homeOf({ roles: [], platformRoles: [role] })).toBe(CONSOLE_HOME);
    expect(CONSOLE_HOME).toBe('/console');
    expect(surfaceOf({ roles: [role], platformRoles: [role] })).toBe('tenant');
    expect(surfaceOf({ roles: [role], platformRoles: [] })).toBe('tenant');
    expect(homeOf({ roles: [], platformRoles: [] })).toBe('/');
    // No session yet: the tenant surface, whose gate sends the visitor to sign in.
    expect(surfaceOf(null)).toBe('tenant');
    expect(homeOf(null)).toBe('/');
  });

  it('shows a destination iff the permission list unlocks it, never by role name', () => {
    expect(unlocks([], [])).toBe(true);
    expect(unlocks(['watch.read'], [])).toBe(false);
    expect(unlocks(['members.manage', 'vocab.manage'], ['vocab.manage'])).toBe(true);
    expect(visibleDestinations('tenant', []).map((d) => d.id)).toEqual(['today', 'my-work']);
    expect(visibleDestinations('tenant', ['search.use']).map((d) => d.id)).toEqual(['today', 'my-work', 'ask']);
  });

  it('orders the phone dock by rank', () => {
    const all = destinations.flatMap((d) => d.anyOfPermissions);
    expect(dockDestinations('tenant', all).map((d) => d.id)).toEqual(['today', 'watch', 'inventory', 'ask']);
    expect(dockDestinations('console', all).map((d) => d.id)).toEqual(['console-queue', 'console-vocabularies', 'console-sources']);
  });

  // iOS shows at most four tabs plus More (UIKit UITabBarController), and
  // More is always the fifth item here (design/system/navigation.md 2). A
  // fifth ranked destination would silently drop out of the bar, so the cap
  // lives in this test and nowhere in the code.
  it('ranks at most four destinations per surface, so every ranked one fits in the tab bar beside More', () => {
    const MAX_TABS_BESIDE_MORE = 4;
    for (const surface of ['tenant', 'console'] as const) {
      expect(destinations.filter((d) => d.surface === surface && d.dockRank !== undefined).length).toBeLessThanOrEqual(MAX_TABS_BESIDE_MORE);
    }
  });

  it('puts every visible destination that is not a tab in More, and never promotes an unranked one', () => {
    const all = destinations.flatMap((d) => d.anyOfPermissions);
    expect(moreDestinations('tenant', all).map((d) => d.id)).toEqual(['my-work', 'roadmap', 'gaps', 'applies', 'private-records', 'admin']);
    expect(moreDestinations('console', all).map((d) => d.id)).toEqual(['console-change-facts', 'console-agent-identities', 'console-agents', 'console-evaluation', 'console-system-health']);

    expect(dockDestinations('tenant', []).map((d) => d.id)).toEqual(['today']);
    // My work needs no permission (HOM-05), so even an empty list has it in More.
    expect(moreDestinations('tenant', []).map((d) => d.id)).toEqual(['my-work']);

    // A ranked destination the person cannot open is skipped; the rest move up
    // and the empty slot stays empty rather than taking Roadmap or Admin.
    const noWatch = all.filter((p) => p !== 'watch.read');
    expect(dockDestinations('tenant', noWatch).map((d) => d.id)).toEqual(['today', 'inventory', 'ask']);
    expect(moreDestinations('tenant', noWatch).map((d) => d.id)).toEqual(['my-work', 'roadmap', 'gaps', 'applies', 'private-records', 'admin']);
  });

  // What applies sits in the main menu directly after Gaps, under the same grant, and has its page.
  it('puts What applies after Gaps for a reader of the register, with its page', () => {
    expect(visibleDestinations('tenant', ['register.read']).map((d) => d.id)).toEqual(['today', 'my-work', 'gaps', 'applies']);
    expect(findDestination('applies')).toMatchObject({ href: '/applies', labelKey: 'nav.applies', anyOfPermissions: ['register.read'], group: 'secondary' });
    expect(catalogs.en['nav.applies']).toBe('What applies');
    expect(catalogs.sv['nav.applies']).toBe('Vad som gäller');
    expect(existsSync(join(import.meta.dirname, '..', '..', 'app', '(tenant)', 'applies', 'page.tsx'))).toBe(true);
  });

  // OWN-03: the organisation's own queue has a way in for those who may decide there, and its page.
  it('lists Our own records for a person who may decide them, after What applies', () => {
    expect(visibleDestinations('tenant', ['register.read', 'private_records.approve']).map((d) => d.id)).toEqual(['today', 'my-work', 'gaps', 'applies', 'private-records']);
    expect(visibleDestinations('tenant', ['register.read']).map((d) => d.id)).not.toContain('private-records');
    expect(findDestination('private-records')).toMatchObject({ href: '/private-records', anyOfPermissions: ['private_records.approve'], group: 'secondary' });
    expect(existsSync(join(import.meta.dirname, '..', '..', 'app', '(tenant)', 'private-records', 'page.tsx'))).toBe(true);
  });

  // One session can hold organisation roles and library roles (SEB edition).
  it('links the organisation app to the console for anyone who can open a console page, and the console back to Today', () => {
    const member = { roles: [{ key: 'admin' }], platformRoles: [] };
    const both = { roles: [{ key: 'compliance_officer' }], platformRoles: [{ key: 'library_editor' }] };
    const libraryOnly = { roles: [], platformRoles: [{ key: 'library_editor' }] };
    // An organisation admin holds agents.manage, which opens Agent identities in the console.
    expect(crossingDestinations('tenant', ['watch.read', 'agents.manage'], member).map((d) => [d.id, d.href])).toEqual([['library-console', '/console']]);
    expect(crossingDestinations('tenant', ['proposals.review'], both).map((d) => d.id)).toEqual(['library-console']);
    expect(crossingDestinations('tenant', ['watch.read', 'members.manage'], member)).toEqual([]);
    expect(crossingDestinations('console', ['proposals.review'], both).map((d) => [d.id, d.href])).toEqual([['back-to-today', '/']]);
    // Someone who holds only library roles works in the console and has nowhere to go back to.
    expect(crossingDestinations('console', ['proposals.review'], libraryOnly)).toEqual([]);
    expect(crossingDestinations('console', [], null)).toEqual([]);
    // Neither link is a registered destination: no page gates on it and no tab bar ranks it.
    expect(findDestination('library-console')).toBeUndefined();
    expect(findDestination('back-to-today')).toBeUndefined();
    for (const key of ['nav.libraryConsole', 'nav.backToToday', 'nav.privateRecords'] as const) {
      expect(catalogs.en[key]).toBeTruthy();
      expect(catalogs.sv[key]).toBeTruthy();
    }
  });

  it('knows when the current page lives in More, account pages included', () => {
    const all = destinations.flatMap((d) => d.anyOfPermissions);
    for (const path of ['/work', '/roadmap', '/admin/members', '/me/sessions', '/me/calendar-feeds']) {
      expect(isInMore('tenant', all, path)).toBe(true);
    }
    for (const path of ['/', '/watch', '/watch/42']) {
      expect(isInMore('tenant', all, path)).toBe(false);
    }
  });

  it('marks the current destination by path prefix, with Today exact', () => {
    const today = findDestination('today');
    const watch = findDestination('watch');
    if (today === undefined || watch === undefined) throw new Error('seed missing');
    expect(isCurrent(today, '/')).toBe(true);
    expect(isCurrent(today, '/watch')).toBe(false);
    expect(isCurrent(watch, '/watch')).toBe(true);
    expect(isCurrent(watch, '/watch/123')).toBe(true);
    expect(isCurrent(watch, '/watchlist')).toBe(false);
    expect(findDestination('nope')).toBeUndefined();
  });

  it('keeps admin sections and account links under their parent, gated by their own permission', () => {
    expect(childDestinations('admin', ['members.manage']).map((d) => d.id)).toEqual(['admin-organisation', 'admin-licences', 'admin-members']);
    expect(childDestinations('admin', ['roles.manage', 'security.manage']).map((d) => d.id)).toEqual([
      'admin-organisation',
      'admin-licences',
      'admin-roles',
      'admin-security-log',
      'admin-security',
    ]);
    // Chunk 2: the vocabulary screen needs vocab.manage; the footprint screen
    // opens for either footprint grant and is read-only without the first.
    expect(childDestinations('admin', ['vocab.manage']).map((d) => d.id)).toEqual(['admin-organisation', 'admin-licences', 'admin-vocabularies']);
    expect(childDestinations('admin', ['footprint.request']).map((d) => d.id)).toEqual(['admin-organisation', 'admin-licences', 'admin-footprint']);
    expect(childDestinations('admin', ['footprint.approve']).map((d) => d.id)).toEqual(['admin-organisation', 'admin-licences', 'admin-footprint']);
    // Feedback triage (FBK-03) is the product team's alone, and it alone puts Admin in their rail.
    expect(childDestinations('admin', ['feedback.manage']).map((d) => d.id)).toEqual(['admin-organisation', 'admin-licences', 'admin-feedback']);
    expect(visibleDestinations('tenant', ['feedback.manage']).map((d) => d.id)).toEqual(['today', 'my-work', 'admin']);
    expect(existsSync(join(import.meta.dirname, '..', '..', 'app', '(tenant)', 'admin', 'feedback', 'page.tsx'))).toBe(true);
    // An approver who holds nothing else still reaches /admin to find it.
    expect(visibleDestinations('tenant', ['footprint.approve']).map((d) => d.id)).toEqual(['today', 'my-work', 'admin']);
    // Notifications (COL-02) is any member's own inbox, first in the account group. My
    // feedback (FBK-02) is there for whoever may send feedback.
    expect(childDestinations(ACCOUNT_PARENT, []).map((d) => d.href)).toEqual(['/notifications', '/me/out-of-office', '/me/sessions']);
    expect(childDestinations(ACCOUNT_PARENT, ['feedback.create']).map((d) => d.href)).toEqual(['/notifications', '/me/out-of-office', '/me/feedback', '/me/sessions']);
    expect(existsSync(join(import.meta.dirname, '..', '..', 'app', '(tenant)', 'me', 'feedback', 'page.tsx'))).toBe(true);
    // Calendar feeds needs the grant the roadmap needs (HOM-04), so it joins the
    // account links only for a reader who holds it, and never unlocks anything else.
    expect(childDestinations(ACCOUNT_PARENT, ['roadmap.read']).map((d) => d.href)).toEqual(['/notifications', '/me/out-of-office', '/me/sessions', '/me/calendar-feeds']);
    expect(visibleDestinations('tenant', ['roadmap.read']).map((d) => d.id)).toEqual(['today', 'my-work', 'roadmap']);
    // Children never reach the rail or the dock.
    const all = destinations.flatMap((d) => d.anyOfPermissions);
    expect(visibleDestinations('tenant', all).every((d) => d.parent === undefined)).toBe(true);
    expect(dockDestinations('tenant', all).map((d) => d.id)).toEqual(['today', 'watch', 'inventory', 'ask']);
    for (const child of destinations.filter((d) => d.parent !== undefined && d.parent !== ACCOUNT_PARENT)) {
      expect(findDestination(child.parent ?? '')).toBeDefined();
    }
  });

  // D-137: Admin's tab bar reaches every admin page, each from exactly one group.
  it('puts every admin page in exactly one group of the tab bar', () => {
    const adminPages = destinations.filter((d) => d.parent === 'admin' || d.parent === 'admin-agents').map((d) => d.id);
    const grouped = ADMIN_GROUPS.flatMap((g) => g.pages);
    expect([...grouped].sort()).toEqual([...adminPages].sort());
    expect(new Set(grouped).size).toBe(grouped.length);
    expect(adminGroups(['audit.read']).map((g) => g.id)).toEqual(['organisation', 'logs']);
    expect(adminGroups(['feedback.manage']).find((g) => g.id === 'people')?.pages.map((d) => d.id)).toEqual(['admin-feedback']);
    // Licences sits second in Organisation, for any member, and has its page.
    expect(adminGroups(['audit.read']).find((g) => g.id === 'organisation')?.pages.map((d) => d.id)).toEqual(['admin-organisation', 'admin-licences']);
    expect(ADMIN_GROUPS.find((g) => g.id === 'organisation')?.pages.slice(0, 3)).toEqual(['admin-organisation', 'admin-licences', 'admin-footprint']);
    expect(existsSync(join(import.meta.dirname, '..', '..', 'app', '(tenant)', 'admin', 'licences', 'page.tsx'))).toBe(true);
    const agents = adminGroups(['watch.read', 'agent_access.manage']).find((g) => g.id === 'agents');
    expect(currentAdminPage(agents?.pages ?? [], '/admin/agents/access')?.id).toBe('admin-agents-access');
  });

  // AUD-01: audit.read is in every system role, so the audit log is the one
  // admin section a reader reaches, and it is what puts Admin in their rail.
  it('lets any member reach Admin for the audit log and the organisation profile', () => {
    expect(visibleDestinations('tenant', ['audit.read']).map((d) => d.id)).toEqual(['today', 'my-work', 'admin']);
    expect(childDestinations('admin', ['audit.read']).map((d) => d.id)).toEqual(['admin-organisation', 'admin-licences', 'admin-audit-log']);
    expect(findDestination('admin-audit-log')?.href).toBe('/admin/audit-log');
    expect(existsSync(join(import.meta.dirname, '..', '..', 'app', '(tenant)', 'admin', 'audit-log', 'page.tsx'))).toBe(true);
  });

  it('has unique ids and hrefs, and a label in every language', () => {
    const ids = destinations.map((d) => d.id);
    const hrefs = destinations.map((d) => d.href);
    expect(new Set(ids).size).toBe(ids.length);
    expect(new Set(hrefs).size).toBe(hrefs.length);
    for (const d of destinations) {
      expect(catalogs.en[d.labelKey]).toBeTruthy();
      expect(catalogs.sv[d.labelKey]).toBeTruthy();
    }
  });

  it('gives a tab its short label in every language where it has one, and Ask needs none', () => {
    // Search needed "Search" while its label was "Search and ask"; since D-104 the destination is Ask, one word.
    const short = destinations.filter((d) => d.shortLabelKey !== undefined);
    for (const d of short) {
      const key = d.shortLabelKey ?? d.labelKey;
      expect(catalogs.en[key]).toBeTruthy();
      expect(catalogs.sv[key]).toBeTruthy();
    }
    expect(findDestination('ask')?.shortLabelKey).toBeUndefined();
    expect(catalogs.en['nav.ask']).toBe('Ask');
    expect(catalogs.sv['nav.ask']).toBe('Fråga');
  });
});
