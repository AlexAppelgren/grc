import type { Page } from '@playwright/test';

import { expect, test } from './support/api-guard';
import { SEEDED_OWN_INSTRUMENT, SEEDED_OWN_OBLIGATION } from './support/own-records';
import { LOGINS, signInAs } from './support/sign-in';
import { lockTenantAScope, unlockTenantAScope } from './support/tenant-scope';

// library: the @e2e scenarios from backend/apps/library/app.md, on the SEB edition's stack. There
// is one organisation, so the steps that read another bank's copy of a record are gone; what
// they proved is the integration tests'. The scenario ID in a title is what the coverage gates
// look for.
//
// The seed's anchor date, which the inventory list is read as of. The cards
// themselves open on today's date, so a step on a card either chooses a
// version by its own chip, types the date it reads as of, or asserts only
// what reads the same on both sides of 2026-10-01, the day the research
// payment rules change: a run after that day must pass unchanged.
const AS_OF = '2026-09-16';

// The day the research payment rules change. The provision tree opens on the
// version in force today where the organisation is (Europe/Stockholm), so a
// journey works out which version that is from the same local date
// rather than assuming one.
const AMENDMENT_DAY = '2026-10-01';

function tenantToday(): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Stockholm', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
}

// Library titles are rows, not catalog copy, so a record is found by its
// stable key and never by a quoted literal.
const RESEARCH = 'obl-research-payments';
const DORA = 'obl-dora-ict-register';
const ESMA = 'obl-esma-warnings';
// c8-ui-inventory-overlay: a duty the organisation keeps in its register as partly compliant,
// owned by its compliance officer, and one its retail compliance team owns
// (Seed/E2ESeed.Register.cs).
const COSTS = 'obl-costs-charges';
const SUITABILITY = 'obl-suitability';

/** The inventory as one list of obligations (Group by None), read as of the seed's date. */
async function openInventory(page: Page): Promise<void> {
  await page.goto(`/inventory?group=none&asOf=${AS_OF}`);
  await expect(page.locator('[data-obligation-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
}

/** From the inventory to one card, by stable key: the row's link carries the id. */
async function openObligation(page: Page, stableKey: string): Promise<void> {
  await openInventory(page);
  await page.locator(`[data-obligation="${stableKey}"]`).click();
  await expect(page.locator(`[data-obligation="${stableKey}"] [data-header-pills]`)).toBeVisible();
}

/** The inventory grouped by regulation, then one regulation's page by stable key: its name is the link. */
async function openInstrument(page: Page, stableKey: string): Promise<void> {
  await page.goto('/inventory');
  await expect(page.locator('[data-instrument-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
  await page.locator(`[data-instrument="${stableKey}"] h3 a`).click();
  await expect(page).toHaveURL(/\/inventory\/instruments\/[0-9a-f-]{36}$/);
  await expect(page.locator(`[data-instrument="${stableKey}"] [data-header-pills]`)).toBeVisible();
}

/** The session's own call on a full load: who is signed in. */
const SESSION_CALLS = new Set(['/api/v1/me']);

/**
 * Loads a card from its address, as a bookmark or a reload does, and returns the API calls it
 * sent once the session was back, with whether any of them was sent only after another had
 * answered: a second round.
 */
async function loadCardCounting(page: Page, stableKey: string): Promise<{ calls: string[]; chained: string[] }> {
  await openInventory(page);
  const href = await page.locator(`[data-obligation="${stableKey}"]`).first().getAttribute('href');
  expect(href).not.toBeNull();
  const calls: string[] = [];
  const chained: string[] = [];
  let answered = false;
  page.on('request', (request) => {
    const path = new URL(request.url()).pathname;
    if (!path.startsWith('/api/') || SESSION_CALLS.has(path)) return;
    calls.push(path);
    if (answered) chained.push(path);
  });
  page.on('requestfinished', (request) => {
    const path = new URL(request.url()).pathname;
    if (path.startsWith('/api/') && !SESSION_CALLS.has(path)) answered = true;
  });
  await page.goto(href ?? '');
  await expect(page.locator(`[data-obligation="${stableKey}"] [data-header-pills]`)).toBeVisible();
  await expect(page.locator('[data-applicability-panel]')).toBeVisible();
  await expect(page.locator('[data-related-changes]')).toBeVisible();
  await page.waitForLoadState('networkidle');
  return { calls, chained };
}

function headerPills(page: Page) {
  return page.locator('[data-header-pills] [data-pill]');
}

test.describe('library journeys @seb', () => {
  test("INV-S1: An instrument carries its identity, dates and lineage", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openInstrument(page, 'fffs-2017-2');

    // The short name is the heading (INV-09); the jurisdiction is brand, the level and
    // binding force information: a tone is chosen by slot or kind, never by a person.
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('FFFS 2017:2');
    await expect(headerPills(page)).toHaveText(['Supervisory regulation', 'Binding', 'Sweden', 'Securities']);
    await expect(headerPills(page).nth(0)).toHaveAttribute('data-pill', 'information');
    await expect(headerPills(page).nth(1)).toHaveAttribute('data-pill', 'information');
    await expect(headerPills(page).nth(2)).toHaveAttribute('data-pill', 'brand');
    // What applies is said before the list: how many duties the library holds, and how
    // many of them our scope takes (INV-09).
    await expect(page.locator('[data-obligations-panel] [data-applies-counts]')).toContainText('in the library.');

    // Identity: official reference, ELI where available (FFFS has none), the
    // authority and the in-force date with its day precision.
    const identity = page.locator('[data-identity-panel]');
    await expect(identity.getByText('FFFS 2017:2')).toBeVisible();
    await expect(identity.getByText('Not available')).toBeVisible();
    // The authority, a library fact rather than app copy (playbook's copy-drift check
    // only scans getByText for app copy, so a data value asserts through a locator).
    await expect(identity).toContainText('Finansinspektionen');
    await expect(identity.getByText('In force from 3 Jan 2018')).toBeVisible();

    // Lineage, grouped by relation and direction: FFFS 2026:11 amends this
    // instrument, and this instrument implements the delegated directive
    // (INV-01, T13's seeded amendment). Both are library facts, so they are
    // found through the group's key rather than quoted copy.
    // Each related regulation is a link to its own page; Back leads to the inventory grouped by regulation.
    await expect(page.locator('[data-lineage-group="amends:incoming"] [data-lineage-instrument="fffs-2026-11"] a')).toHaveAttribute('href', /^\/inventory\/instruments\/[0-9a-f-]{36}$/);
    await expect(page.locator('[data-lineage-group="implements:outgoing"] [data-lineage-instrument="celex-32017l0593"] a')).toHaveAttribute('href', /^\/inventory\/instruments\/[0-9a-f-]{36}$/);
    await expect(page.locator('a[href="/inventory"]', { hasText: '←' })).toBeVisible();

    // The obligations come first, the provisions under them (INV-09).
    const obligations = page.locator('[data-obligations-panel]');
    await expect(page.locator('[data-obligations-panel] ~ [data-provision-tree]')).toBeVisible();

    // The bank's answers rolled up: the answer filter leads with every obligation in scope,
    // and choosing one narrows the list through the inventory's own applicability filter.
    const answers = obligations.getByRole('group', { name: 'Filter by answer' });
    await expect(answers.getByRole('button').first()).toHaveAttribute('aria-pressed', 'true');
    const undecided = page.waitForResponse(
      (response) => response.url().includes('/api/v1/obligations?') && new URL(response.url()).searchParams.get('applicability') === 'under_assessment',
    );
    await answers.getByRole('button').nth(1).click();
    await undecided;
    await answers.getByRole('button').first().click();
    await expect(answers.getByRole('button').first()).toHaveAttribute('aria-pressed', 'true');
    await expect(obligations.getByLabel('Find an obligation')).toBeVisible();

    // The obligations from this instrument read inside our scope first, the
    // same list the inventory answers when filtered by it (FP-03, FP-04), with
    // the scope as one filter of three values, the total and a way into that list.
    const scope = obligations.getByRole('group', { name: 'Scope' });
    await expect(scope.getByRole('button', { name: 'My scope' })).toHaveAttribute('aria-pressed', 'true');
    await expect(scope.getByRole('button', { name: 'Markets we watch' })).toHaveAttribute('aria-pressed', 'false');
    await expect(scope.getByRole('button', { name: 'Show all items' })).toHaveAttribute('aria-pressed', 'false');
    await expect(obligations.locator(`[data-obligation="${RESEARCH}"]`)).toBeVisible();
    await expect(obligations.locator('[data-obligations-total]')).toHaveText(/^\d+ obligations?$/);
    const inventory = obligations.getByRole('link', { name: 'Open in the inventory' });
    await expect(inventory).toHaveAttribute('href', '/inventory?group=none&instrument=fffs-2017-2');

    // The inventory it opens is filtered by this instrument, and a chip beside
    // the Filters button says so.
    await inventory.click();
    await expect(page.locator(`[data-obligation-rows] [data-obligation="${RESEARCH}"]`)).toBeVisible();
    await expect(page.locator('[data-inventory-filters]').getByRole('button', { name: 'Remove the Regulation filter, FFFS 2017:2' })).toBeVisible();
  });

  test("INV-S2: The provision tree holds verbatim text versions", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openInstrument(page, 'fffs-2017-2');

    // 9 kap. 6 § carries a chip for each version, and opens on the current
    // text: the version in force today where the bank is, which changes on
    // 1 October 2026 when the amendment takes effect. The journey works out
    // which chip that is from the same date, then chooses each version by its
    // own chip.
    const section = page.locator('[data-provision="fffs-2017-2/9-6"]');
    await expect(section).toBeVisible();
    const before = section.getByRole('button', { name: 'In force 3 Jan 2018 to 30 Sept 2026' });
    const amended = section.getByRole('button', { name: 'In force from 1 Oct 2026' });
    const amendedToday = tenantToday() >= AMENDMENT_DAY;
    await expect(before).toHaveAttribute('aria-pressed', String(!amendedToday));
    await expect(amended).toHaveAttribute('aria-pressed', String(amendedToday));

    await before.click();
    await expect(before).toHaveAttribute('aria-pressed', 'true');
    await expect(amended).toHaveAttribute('aria-pressed', 'false');

    await amended.click();
    await expect(amended).toHaveAttribute('aria-pressed', 'true');
    // The transitional note is the fixture's own text (T8), not app copy.
    await expect(section).toContainText('The annual assessment is first due for research received after 1 October 2026.');

    // The text is the rule's own words (D-142): FI published it in Swedish, so the English
    // the officer reads first is a machine translation and says so, and the Swedish original
    // is one chip away. 6 § holds 6.1 § under it, so its own label and text come first.
    const label = section.locator('[data-provision-label]').first();
    const text = section.locator('[data-provision-text]').first();
    await expect(label).toHaveText('Machine translation from Swedish. The original is authoritative.');
    await expect(text).toHaveAttribute('lang', 'en');
    const original = section.getByRole('button', { name: 'Swedish, original' }).first();
    await original.click();
    await expect(label).toHaveText('Swedish, original');
    await expect(text).toHaveAttribute('lang', 'sv');
    await section.getByRole('button', { name: 'English', exact: true }).first().click();
    await expect(text).toHaveAttribute('lang', 'en');

    // "Show what changed" opens the sentence-level diff between the two
    // versions, names both of them, and, taken in the English the officer
    // reads, says it is a machine translation.
    await section.getByRole('button', { name: 'Show what changed' }).click();
    const banner = section.locator('[data-diff-banner]');
    await expect(banner).toContainText('in force from 3 Jan 2018');
    await expect(banner).toContainText('in force from 1 Oct 2026');
    await expect(label).toHaveText('Machine translation from Swedish. The original is authoritative.');
    await expect(section.locator('[data-legal-text] ins, [data-legal-text] del').first()).toBeVisible();
    // Taken again in the Swedish original, the diff is labelled the original.
    await original.click();
    await expect(label).toHaveText('Swedish, original');
    await expect(text).toHaveAttribute('lang', 'sv');
    await expect(section.locator('[data-legal-text] ins').first()).toBeVisible();

    // The provision half of INV-S7: with 6 § expanded, the card still shows
    // the instrument's own source link and verified date (chunk3-rest-T17).
    await expect(page.getByRole('link', { name: 'Source' })).toHaveAttribute('href', /^https?:\/\//);
    await expect(page.locator('[data-identity-panel]').getByText('Last verified')).toBeVisible();
  });

  test("INV-S16: A regulation says what it is and what applies", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);

    // The inventory pages its regulations: the range of the total, and every row at once on request.
    await page.goto('/inventory');
    const pager = page.locator('[data-list-pager]');
    await expect(pager.locator('[data-pager-range]')).toContainText(' of ');
    await pager.getByRole('combobox').selectOption('all');
    await expect(pager.getByRole('button', { name: 'Next' })).toHaveCount(0);

    // The card leads with the short name, says what applies before the list, and names the
    // obligations by the level of the regulation: these are a supervisor's rules.
    await openInstrument(page, 'fffs-2017-2');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('FFFS 2017:2');
    // Under the short name, the authority's own name, which no machine made (a library fact,
    // read through a locator rather than as app copy).
    await expect(page.locator('[data-instrument="fffs-2017-2"] h1 + p')).toHaveText('FFFS 2017:2 om värdepappersrörelse');
    await expect(page.locator('[data-name-machine]')).toHaveCount(0);
    // The provisions say what each text is: no line above a text is left unlabelled.
    const provisionLabels = page.locator('[data-provision-tree] [data-provision-label]');
    await expect(provisionLabels.first()).toBeVisible();
    await expect(provisionLabels.filter({ hasNotText: /^(Machine translation from \w+\. The original is authoritative\.|\w+, original|\w+, official text)$/ })).toHaveCount(0);
    const obligations = page.locator('[data-obligations-panel]');
    await expect(obligations.getByRole('heading', { name: 'Obligations from these rules' })).toBeVisible();
    await expect(obligations.locator('[data-applies-counts]')).toContainText('in the library.');
  });

  // The seeded directive carries the reference real directives carry ("Directive 2014/65/EU"),
  // which LVM (SE, in the organisation's scope) and Verdipapirhandelloven (NO, outside it) both name in
  // what they implement (Seed/prototype_data.json).
  test("INV-S21: A directive opens its national laws in place, with their obligations", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await page.goto('/inventory');
    const pager = page.locator('[data-list-pager]');
    await pager.getByRole('combobox').selectOption('all');
    await page.locator('[data-instrument="celex-32014l0065"] h3 a').click();
    await expect(page.locator('[data-instrument="celex-32014l0065"] [data-header-pills]')).toBeVisible();

    // The directive holds no duties of its own: it says so, then the totals over the laws the
    // library holds, never claiming the list is complete.
    const obligations = page.locator('[data-obligations-panel]');
    await expect(obligations.getByRole('heading', { name: 'Obligations from this directive' })).toBeVisible();
    await expect(obligations.locator('[data-national-totals]')).toContainText('national laws the library holds.');

    // The law with duties in our scope comes first and starts open, its first page read in place.
    const laws = obligations.locator('[data-national-law]');
    await expect(laws.first()).toHaveAttribute('data-national-law', 'sfs-2007-528');
    const swedish = obligations.locator('[data-national-law="sfs-2007-528"]');
    await expect(swedish.locator('[data-slot="fold-trigger"]')).toHaveAttribute('aria-expanded', 'true');
    await expect(swedish.locator('[data-obligation]').first()).toBeVisible();
    await expect(swedish.locator('[data-see-all]')).toHaveAttribute('href', /^\/inventory\/instruments\/[0-9a-f-]{36}$/);

    // A law with none in our scope starts closed, and opens on request with the way to all of its duties.
    const norwegian = obligations.locator('[data-national-law="no-lov-2007-06-29-75"]');
    const toggle = norwegian.locator('[data-slot="fold-trigger"]');
    await expect(toggle).toHaveAttribute('aria-expanded', 'false');
    // Its name opens its page in one click, without opening the fold.
    await expect(norwegian.locator('[data-law-link]')).toHaveAttribute('href', /^\/inventory\/instruments\/[0-9a-f-]{36}$/);
    await toggle.click();
    await expect(norwegian.locator('[data-see-all]')).toBeVisible();

    // "See all" opens the law's own page.
    await swedish.locator('[data-see-all]').click();
    await expect(page.locator('[data-instrument="sfs-2007-528"] [data-header-pills]')).toBeVisible();
  });

  test("INV-S24: The inventory shows each regulation with its obligations in one view", async ({ page }) => {
    // INV-01, INV-03, FP-03, added for the SEB edition (SPEC 3): one view, grouped by regulation
    // by default, each regulation with its counts from the page's one read, opening in place to
    // the same rows as the list. Read only, so nothing here needs restoring.
    await signInAs(page, LOGINS.complianceOfficer);
    const reads: string[] = [];
    // The library reads the inventory sends, and only those: the page signing in landed on is not counted.
    page.on('request', (request) => {
      const path = new URL(request.url()).pathname;
      if (new URL(page.url()).pathname === '/inventory' && (path === '/api/v1/instruments' || path === '/api/v1/obligations')) reads.push(path);
    });
    const listed = page.waitForResponse((response) => new URL(response.url()).pathname === '/api/v1/instruments');
    await page.goto('/inventory');
    const body = (await (await listed).json()) as {
      total: number;
      items: { stableKey: string; obligationCount: number; counts: { inLibrary: number; inScope: number; undecided: number | null; openGaps: number | null } }[];
    };
    await expect(page.getByRole('group', { name: 'Group by' }).getByRole('button', { name: 'Regulation', exact: true })).toHaveAttribute('aria-pressed', 'true');
    await expect(page.locator('[data-instrument-rows] [data-instrument]')).toHaveCount(Math.min(body.total, 20));

    // Each regulation says what the library holds, what falls in the scope and, for a reader
    // of the register, what is still to decide and the open gaps, all from that one read.
    const fffs = body.items.find((row) => row.stableKey === 'fffs-2017-2');
    expect(fffs).toBeDefined();
    const research = page.locator('[data-instrument="fffs-2017-2"]');
    const counts = research.locator('[data-regulation-counts]');
    await expect(counts.locator('[data-count="inLibrary"]')).toHaveText(`${fffs?.counts.inLibrary} in the library`);
    await expect(counts.locator('[data-count="inScope"]')).toHaveText(`${fffs?.counts.inScope} in your scope`);
    await expect(counts.locator('[data-count="undecided"]')).toHaveText(`${fffs?.counts.undecided} to decide`);
    await expect(counts.locator('[data-count="openGaps"]')).toHaveText(/^\d+ open gaps?$/);
    expect(reads).toEqual(['/api/v1/instruments']);

    // A regulation opens in place to the same rows as the list, read for it alone, its name the way to its page.
    const toggle = research.locator('[data-regulation-toggle]');
    await expect(toggle).toHaveAttribute('aria-expanded', 'false');
    await toggle.click();
    await expect(toggle).toHaveAttribute('aria-expanded', 'true');
    const rows = research.locator('[data-regulation-rows] [data-obligation]');
    await expect(rows).toHaveCount(Math.min(fffs?.obligationCount ?? 0, 20));
    await expect(research.locator(`[data-obligation="${RESEARCH}"]`)).toBeVisible();
    expect(reads).toEqual(['/api/v1/instruments', '/api/v1/obligations']);
    await expect(research.locator('h3 a')).toHaveAttribute('href', /^\/inventory\/instruments\/[0-9a-f-]{36}$/);

    // Bulk tagging acts on the obligation rows in view here as in the list.
    await research.locator(`[data-obligation-select="${RESEARCH}"]`).check();
    await expect(page.locator('[data-bulk-selection]')).toContainText('1 selected');
    await toggle.click();
    await expect(page.locator('[data-bulk-selection]')).toHaveCount(0);

    // A directive holds no obligation of its own, and its row says so rather than opening.
    await page.locator('[data-list-pager]').getByRole('combobox').selectOption('all');
    const directive = page.locator('[data-instrument="celex-32014l0065"]');
    await expect(directive.locator('[data-regulation-empty]')).toContainText('A directive binds the member states');
    await expect(directive.locator('[data-regulation-toggle]')).toHaveCount(0);

    // A filter only an obligation has keeps the regulations with an obligation it lets
    // through and narrows the rows under each: here, the duties that apply to us.
    await page.goto('/inventory?applicability=applies&instrument=fffs-2017-2');
    const applying = page.locator('[data-instrument="fffs-2017-2"] [data-regulation-rows] [data-obligation]');
    await expect(applying.first()).toBeVisible();
    await expect(applying).toHaveCount(await applying.filter({ has: page.locator('[data-pill="positive"]', { hasText: /^Applies$/ }) }).count());
    await expect(page.locator(`[data-instrument="fffs-2017-2"] [data-obligation="${COSTS}"]`)).toBeVisible();
    await page.goto('/inventory?applicability=applies');
    await expect(page.locator('[data-instrument-rows] [data-instrument]').first()).toBeVisible();
    await expect(page.locator('[data-instrument="celex-32014l0065"]')).toHaveCount(0);

    // Group by None is the list of obligations, as before, with the filters kept in the URL.
    await page.getByRole('group', { name: 'Group by' }).getByRole('button', { name: 'None', exact: true }).click();
    await expect(page).toHaveURL(/\/inventory\?group=none&applicability=applies$/);
    await expect(page.locator(`[data-obligation-rows] [data-obligation="${COSTS}"]`)).toBeVisible();

    // A link to the old Regulations tab opens the grouped view.
    await page.goto('/inventory?tab=instruments');
    await expect(page).toHaveURL(/\/inventory$/);
    await expect(page.getByRole('group', { name: 'Group by' }).getByRole('button', { name: 'Regulation', exact: true })).toHaveAttribute('aria-pressed', 'true');
    await expect(page.locator('[data-instrument-rows] [data-instrument]').first()).toBeVisible();
  });

  test("INV-S25: One search in the grouped inventory finds regulations and their obligations", async ({ page }) => {
    // INV-01, INV-03, SRC-01, SRC-02, FP-03, added for the SEB edition (SPEC 3): the grouped
    // view's one search finds a regulation of hundreds of obligations by a few of them, opens it
    // to those alone with a true count, and leads to its page running the same hybrid search. The
    // seed's Consumer Duty holds 340 duties, twelve of them about default nudges, in the United
    // Kingdom, outside the scope, so the view asks for every item. The phrase puts the words in
    // another order, so it is in no title: only the hybrid search finds it. Read only.
    const phrase = 'nudges default';
    await signInAs(page, LOGINS.complianceOfficer);
    await page.goto('/inventory?scope=all');
    const box = page.getByRole('searchbox', { name: 'Search the inventory' });
    await expect(box).toHaveAttribute('placeholder', 'Search regulations and their obligations, like PRIN 2A or nudging in onboarding');
    const searched = page.waitForResponse((response) => new URL(response.url()).pathname === '/api/v1/instruments/search' && response.request().method() === 'POST');
    await box.fill(phrase);
    await box.press('Enter');
    const answer = await searched;
    // The phrase travels in the body, never in an address the request logs keep.
    expect(new URL(answer.url()).search).toBe('');
    expect(answer.request().postDataJSON()).toMatchObject({ q: phrase, footprint: 'all' });
    const body = (await answer.json()) as { matchesComplete: boolean | null; items: { stableKey: string; obligationCount: number; foundByName: boolean | null; matches: { stableKey: string }[] | null }[] };
    await expect(page.locator('[data-regulation-search-count]')).toHaveText(/^\d+ regulations? match(es)? by name or in (its|their) obligations$/);
    await expect(page.locator('[data-regulation-search-count]')).toHaveAttribute('role', 'status');

    // The regulation of the best match comes first, found through its obligations, open to its twelve matches and no other.
    const prin = page.locator('[data-instrument="uk-fca-prin-2a"]');
    await expect(page.locator('[data-instrument-rows] [data-instrument]').first()).toHaveAttribute('data-instrument', 'uk-fca-prin-2a');
    expect(body.items[0]).toMatchObject({ stableKey: 'uk-fca-prin-2a', obligationCount: 340, foundByName: false });
    const toggle = prin.locator('[data-regulation-toggle]');
    await expect(toggle).toHaveAttribute('aria-expanded', 'true');
    await expect(toggle).toHaveText('Hide the matches');
    const matched = prin.locator('[data-regulation-rows] [data-obligation]');
    await expect(matched).toHaveCount(12);
    for (const title of await matched.locator('h3').allTextContents()) {
      expect(title).toContain('Default nudges');
      expect(title.toLowerCase()).not.toContain(phrase);
    }
    // Twelve is every match: the search ranked a small set exactly and stopped short of its depth, so the count says so exactly.
    expect(body.matchesComplete).toBe(true);
    await expect(page.locator('[data-search-partial]')).toHaveCount(0);
    await expect(prin.locator('[data-regulation-matches="every"]')).toHaveText('12 of its 340 obligations match, best first');
    await expect(prin.getByRole('group', { name: '12 of its 340 obligations match, best first' })).toBeVisible();

    // The link leads to the regulation's page running the same search, outside the scope as here;
    // the page reads the phrase after # once and clears it from the address.
    const link = prin.locator('[data-regulation-search-link]');
    await expect(link).toHaveText(`Search “${phrase}” on the regulation’s page`);
    const onPage = page.waitForResponse((response) => new URL(response.url()).pathname === '/api/v1/instruments/search' && response.request().postDataJSON()?.instrument === 'uk-fca-prin-2a');
    await link.click();
    expect((await onPage).request().postDataJSON()).toMatchObject({ q: phrase, instrument: 'uk-fca-prin-2a', footprint: 'all', limit: 1 });
    await expect(page).toHaveURL(/\/inventory\/instruments\/[0-9a-f-]{36}$/);
    const panel = page.locator('[data-obligations-panel]');
    await expect(panel.getByLabel('Find an obligation')).toHaveValue(phrase);
    await expect(panel.getByRole('button', { name: 'Show all items' })).toHaveAttribute('aria-pressed', 'true');
    await expect(panel.locator('[data-obligations-total]')).toHaveText('12 obligations');
    const onPageRows = panel.locator('[data-obligation]');
    await expect(onPageRows).toHaveCount(12);
    for (const title of await onPageRows.locator('h3').allTextContents()) expect(title).toContain('Default nudges');

    // Back on the inventory, the search is there again, from this tab's history and never the address.
    await page.goBack();
    await expect(page).toHaveURL(/\/inventory\?scope=all$/);
    await expect(box).toHaveValue(phrase);
    await expect(prin.locator('[data-regulation-matches="every"]')).toHaveText('12 of its 340 obligations match, best first');
  });

  test("INV-S17: The inventory narrows to one country or several", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openInventory(page);

    /** The next list read with these countries, as the server answered it. */
    const listed = (keys: string) =>
      page.waitForResponse((response) => response.url().includes('/api/v1/obligations?') && new URL(response.url()).searchParams.getAll('jurisdiction').join(',') === keys);
    const keysOf = async (answer: Awaited<ReturnType<typeof listed>>) => {
      const body = (await answer.json()) as { items: { jurisdiction: { key: string } }[]; total: number };
      return { keys: new Set(body.items.map((row) => row.jurisdiction.key)), total: body.total };
    };

    // Country is the sheet's first filter. Sweden alone lists Swedish law only.
    await page.getByRole('button', { name: 'Filters', exact: true }).click();
    const sheet = page.getByRole('dialog', { name: 'Filters' });
    await expect(sheet.locator('fieldset').first()).toHaveAccessibleName('Country');
    const country = sheet.getByRole('group', { name: 'Country' });
    const swedish = listed('se');
    await country.getByRole('button', { name: 'Sweden', exact: true }).click();
    const sweden = await keysOf(await swedish);
    expect(sweden.total).toBeGreaterThan(0);
    expect([...sweden.keys]).toEqual(['se']);
    await expect(page).toHaveURL(/[?&]jurisdiction=se(&|$)/);

    // Adding the Union keeps Sweden: either one is enough.
    const both = listed('se,eu');
    await country.getByRole('button', { name: 'European Union', exact: true }).click();
    const union = await keysOf(await both);
    expect(union.total).toBeGreaterThan(sweden.total);
    expect([...union.keys].every((key) => key === 'se' || key === 'eu')).toBe(true);

    // Each country is its own chip, and removing one keeps the other.
    await page.getByRole('button', { name: 'Done' }).click();
    await expect(page.locator('[data-set-filter]')).toHaveText(['Sweden', 'European Union']);
    await page.getByRole('button', { name: 'Remove the Country filter, Sweden' }).click();
    await expect(page.locator('[data-set-filter]')).toHaveText(['European Union']);
    await expect(page).toHaveURL(/[?&]jurisdiction=eu(&|$)/);
  });

  test("INV-S3: An obligation states the duty and its facets", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);

    // The header slots in their order: instrument brand, regime information,
    // binding level information. A tone is chosen by the slot, never by a person.
    // A full load of the card asks for at most four things once the session is back, all at
    // once: the card and the register read, which carries what every panel shows, beside
    // what the page's frame and the tag picker read. No panel asks on its own.
    const load = await loadCardCounting(page, RESEARCH);
    expect(load.calls.length, load.calls.join(', ')).toBeLessThanOrEqual(4);
    expect(load.calls).toEqual(expect.arrayContaining([expect.stringMatching(/^\/api\/v1\/obligations\/[^/]+$/), expect.stringMatching(/^\/api\/v1\/obligations\/[^/]+\/register$/)]));
    expect(load.chained, 'sent only after another call had answered').toEqual([]);

    await openObligation(page, RESEARCH);
    await expect(headerPills(page)).toHaveText(['FFFS 2017:2', 'Securities', 'Binding']);
    await expect(headerPills(page).nth(0)).toHaveAttribute('data-pill', 'brand');
    await expect(headerPills(page).nth(1)).toHaveAttribute('data-pill', 'information');
    await expect(headerPills(page).nth(2)).toHaveAttribute('data-pill', 'information');

    // The duty and its facets: the type, the trigger, what is kept and what it costs.
    const duty = page.locator('[data-duty-panel]');
    await expect(duty.getByText('Type')).toBeVisible();
    await expect(duty.getByText('Record retention')).toBeVisible();
    await expect(page.locator('[data-scope-panel] [data-pill]').first()).toHaveAttribute('data-pill', 'brand');
    // Being on this card is not the judgement that the duty reaches this bank:
    // the header, the duty and its scope carry no compliance status and never
    // read "Applies". The bank's own answer lives only in its applicability
    // panel (REG-01), which an earlier journey on the same run may have set.
    await expect(
      page.locator('[data-header-pills], [data-duty-panel], [data-scope-panel]').getByText('Applies', { exact: true }),
    ).toHaveCount(0);
    await expect(page.locator('[data-applicability-panel]')).toBeVisible();

    // Every service selected reads "All services"; an empty list is no
    // restriction and says so in words, never as an empty row.
    await openObligation(page, DORA);
    await expect(page.locator('[data-scope-panel]').getByText('All services')).toBeVisible();
    await expect(page.locator('[data-scope-panel]').getByText('Not client-specific')).toBeVisible();

    // Guidance a bank complies with or explains, in the binding slot.
    await openObligation(page, ESMA);
    await expect(headerPills(page).getByText('Guidance, comply or explain')).toBeVisible();
    await expect(headerPills(page).getByText('Guidance, comply or explain')).toHaveAttribute('data-pill', 'warning');

    // c8-ui-inventory-overlay (REG-01, REG-02): on the inventory the row carries the bank's
    // own judgement in the applicability and compliance slots, toned by kind, and its owner
    // ends the meta line. Statuses are the bank's rows, so the filter sends the key.
    await page.goto(`/inventory?group=none&asOf=${AS_OF}&complianceStatus=partly_compliant`);
    const costs = page.locator(`[data-obligation-rows] [data-obligation="${COSTS}"]`);
    await expect(costs.getByText('Applies', { exact: true })).toHaveAttribute('data-pill', 'positive');
    await expect(costs.locator('[data-pill="warning"]')).toHaveCount(1);
    await expect(costs).toContainText(LOGINS.complianceOfficer.name);
    // The organisation's tags and "Private to us" keep their places: no row here waits for approval.
    await expect(page.locator('[data-obligation-rows]').getByText(/pending|approval/i)).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Remove the Compliance status filter, Partly compliant', exact: true })).toBeVisible();

    // The filters live in the URL: choosing whether it applies, in the Filters sheet, adds its key beside the rest.
    await page.getByRole('button', { name: 'Filters', exact: true }).click();
    const applies = page.getByRole('dialog', { name: 'Filters' }).getByRole('group', { name: 'Applies to us' });
    await applies.getByRole('button', { name: 'Applies', exact: true }).click();
    await expect(page).toHaveURL(/[?&]complianceStatus=partly_compliant(&|$)/);
    await expect(page).toHaveURL(/[?&]applicability=applies(&|$)/);
    await expect(costs).toBeVisible();
    await applies.getByRole('button', { name: 'Does not apply', exact: true }).click();
    await expect(page).toHaveURL(/[?&]applicability=not_applicable(&|$)/);
    await page.getByRole('button', { name: 'Done', exact: true }).click();
    await expect(page.locator('[data-obligation-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
    await expect(costs).toHaveCount(0);

    // The owning team's filter, by key: the duty the retail compliance team owns, and not
    // the one its officer owns alone.
    await page.goto(`/inventory?group=none&asOf=${AS_OF}&ownerTeam=retail_compliance`);
    await expect(page.locator(`[data-obligation-rows] [data-obligation="${SUITABILITY}"]`)).toBeVisible();
    await expect(page.locator(`[data-obligation-rows] [data-obligation="${COSTS}"]`)).toHaveCount(0);
  });

  test("INV-S4: \"As of\" returns the version in force on a date", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, RESEARCH);

    // Both dates are typed, never taken from today: version 2 of this duty
    // takes effect on 1 October 2026, so a run either side of it would
    // otherwise read a different card.
    const asOf = page.getByLabel('As of');
    await asOf.fill('2026-06-30');
    await expect(page.locator('[data-as-of="2026-06-30"]')).toBeVisible();
    await expect(page.getByText('Showing version 1, in force on 30 Jun 2026.')).toBeVisible();
    await expect(page.locator('[data-version-bar]').getByRole('button', { name: 'Version 1' })).toHaveAttribute('aria-pressed', 'true');

    await asOf.fill('2026-10-01');
    await expect(page.locator('[data-as-of="2026-10-01"]')).toBeVisible();
    await expect(page.getByText('Showing version 2, in force on 1 Oct 2026.')).toBeVisible();
    await expect(page.locator('[data-version-bar]').getByRole('button', { name: 'Version 2, from 1 Oct 2026' })).toHaveAttribute('aria-pressed', 'true');

    // Back to today, and the address stays the record's own.
    await page.getByRole('button', { name: 'Back to today' }).click();
    await expect(page.locator('[data-as-of]')).toHaveCount(0);

    // c8-ui-inventory-overlay: on the inventory "as of" re-reads the wording, never the
    // bank's judgement, and the overlay filters stay in the URL beside the date.
    await page.goto('/inventory?group=none&applicability=applies&complianceStatus=partly_compliant&asOf=2026-06-30');
    const costs = page.locator(`[data-obligation-rows] [data-obligation="${COSTS}"]`);
    await expect(costs.getByText('Applies', { exact: true })).toHaveAttribute('data-pill', 'positive');
    await page.getByRole('button', { name: 'Filters', exact: true }).click();
    const sheet = page.getByRole('dialog', { name: 'Filters' });
    await sheet.getByLabel('As of').fill('2026-10-01');
    await sheet.getByRole('button', { name: 'Done', exact: true }).click();
    await expect(page.locator('[data-as-of="2026-10-01"]')).toBeVisible();
    await expect(page).toHaveURL(/[?&]applicability=applies&complianceStatus=partly_compliant(&|$)/);
    await expect(costs.getByText('Applies', { exact: true })).toHaveAttribute('data-pill', 'positive');
    await expect(costs.locator('[data-pill="warning"]')).toHaveCount(1);
  });

  test("INV-S5: The diff between two versions is at sentence level", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, RESEARCH);

    await page.getByRole('button', { name: 'Show what changed' }).click();
    const banner = page.locator('[data-diff-banner]');
    // Both effective dates are named: version 1 has been in force since the
    // record began, version 2 takes effect on 1 October 2026.
    await expect(banner).toBeVisible();
    await expect(banner).toContainText('in force since it began');
    await expect(banner).toContainText('in force from 1 Oct 2026');

    // Sentence level: the sentences version 2 adds are marked, the ones that
    // stand are not, and a reader hears where the addition starts and ends.
    const text = page.locator('[data-legal-text]');
    await expect(text.locator('ins')).toHaveCount(2);
    await expect(text.locator('ins').first()).toContainText('annual assessment');
    await expect(text.locator('ins').first().getByText('Added text:')).toBeAttached();

    await page.getByRole('button', { name: 'Show what changed' }).click();
    await expect(banner).toHaveCount(0);
  });

  test("INV-S6: Text exists in the original language with labelled translations", async ({ page }) => {
    // The officer reads in English; the research payment summary is written in
    // Swedish, so what they are served is a machine translation and says so.
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, RESEARCH);

    // The summary is bleqq's wording, so its Swedish is the language bleqq wrote in and is
    // never called the original; the rule's own original is the cited provision's (INV-S22).
    const text = page.locator('[data-summary] [data-legal-text]');
    await expect(text.locator('[data-machine-translation]')).toHaveText('Machine-translated from Swedish');
    await expect(text.locator('[lang="en"]')).toBeVisible();

    // The Swedish summary, with no label of its own.
    await page.locator('[data-language-chips]').getByRole('button', { name: 'Swedish' }).click();
    await expect(text.locator('[lang="sv"]')).toBeVisible();
    await expect(text.locator('[data-machine-translation]')).toHaveCount(0);
    await expect(page.locator('[data-summary]')).not.toContainText('original');
  });

  test("INV-S22: A reader sees the rule's own words beside the summary, each labelled for what it is", async ({ page }) => {
    // INV-02, INV-05: the research payment duty cites FFFS 2017:2, 9 kap. 6 §, which FI
    // published in Swedish and the library holds with an English machine translation. Both
    // versions of the section read the same way here, so the run passes either side of the
    // day the rules change.
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, RESEARCH);

    // bleqq's summary says what it is, and names its languages only.
    const summary = page.locator('[data-summary]');
    await expect(summary.getByRole('heading', { name: 'In plain words' })).toBeVisible();
    await expect(summary.locator('[data-language-chips]')).not.toContainText('original');

    // Straight under it, the rule's own words: the section by its reference, linked back to
    // the regulation, with its heading, opened in English for this English reader and
    // labelled as the machine translation it is.
    const words = page.locator('[data-summary] + [data-rule-words]');
    await expect(words.getByRole('heading', { name: "The rule's own words" })).toBeVisible();
    const section = words.locator('[data-provision-words]').first();
    // The library holds the section as "6 §" under "9 kap.": the citation names both.
    await expect(section.locator('[data-provision-ref]')).toHaveText('FFFS 2017:2 9 kap. 6 §');
    await expect(section.locator('h3')).toHaveText('Betalning för analys');
    await expect(section.locator('h3')).toHaveAttribute('lang', 'sv');
    await expect(section.locator('[data-provision-label]')).toHaveText('Machine translation from Swedish. The original is authoritative.');
    await expect(section.locator('[data-provision-text]')).toHaveAttribute('lang', 'en');
    await expect(section.locator('[data-provision-text]')).toContainText('Investment research from a third party');

    // The Swedish original, one chip away, says it is the original.
    await section.getByRole('button', { name: 'Swedish, original' }).click();
    await expect(section.locator('[data-provision-label]')).toHaveText('Swedish, original');
    await expect(section.locator('[data-provision-text]')).toHaveAttribute('lang', 'sv');
    await expect(section.locator('[data-provision-text]')).toContainText('Investeringsanalys från tredje part');

    // The reference goes back to the regulation's own page, and so does the head.
    await expect(section.locator('[data-provision-ref] a')).toHaveAttribute('href', /^\/inventory\/instruments\/[^/]+$/);
    await page.locator('[data-header-pills] [data-instrument-link]').click();
    await expect(page.locator('[data-instrument="fffs-2017-2"] [data-header-pills]')).toBeVisible();
  });

  test("INV-S7: Every record has a source link, a last-verified date and a way to report it", async ({ page }) => {
    // The provision half arrives with the provision tree panel (chunk3-rest-T18).
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, RESEARCH);

    // The public page the record was taken from, and when somebody last held
    // it against that page. The seed leaves no verifier, so no name is claimed.
    const provenance = page.locator('[data-provenance-panel]');
    await expect(provenance.getByText('Source')).toBeVisible();
    await expect(provenance.locator('[data-source-link]')).toHaveAttribute('href', /^https?:\/\//);
    await expect(provenance.getByText('Last verified')).toBeVisible();
    await expect(provenance.locator('[data-last-verified]')).toHaveText(/\d{4}$/);

    // "This looks wrong": the reader's own words, filed inside the organisation.
    await provenance.getByRole('button', { name: 'This looks wrong' }).click();
    const dialog = page.getByRole('dialog', { name: 'What looks wrong?' });
    await expect(dialog.getByText('Colleagues in your organisation read this and take it up. It reaches nobody outside your organisation.')).toBeVisible();
    await expect(dialog.getByRole('button', { name: 'Send report' })).toBeDisabled();
    await dialog.getByLabel('What you see').fill('The English summary says annually; the Swedish original says at least annually.');
    await dialog.getByRole('button', { name: 'Send report' }).click();
    await expect(dialog.getByText('Report sent. Thank you.')).toBeVisible();
    await dialog.getByRole('button', { name: 'Done' }).click();
    await expect(dialog).toBeHidden();

    // The instrument half: the same source link, verified date and report,
    // this time on FFFS 2017:2's own card (chunk3-rest-T17).
    await openInstrument(page, 'fffs-2017-2');
    const identity = page.locator('[data-identity-panel]');
    await expect(page.getByRole('link', { name: 'Source' })).toHaveAttribute('href', /^https?:\/\//);
    await expect(identity.getByText('Last verified')).toBeVisible();
    await expect(identity.locator('[data-last-verified]')).toHaveText(/\d{4}$/);

    await identity.getByRole('button', { name: 'This looks wrong' }).click();
    const instrumentDialog = page.getByRole('dialog', { name: 'What looks wrong?' });
    await instrumentDialog.getByLabel('What you see').fill('The in-force date does not match the source.');
    await instrumentDialog.getByRole('button', { name: 'Send report' }).click();
    await expect(instrumentDialog.getByText('Report sent. Thank you.')).toBeVisible();
    await instrumentDialog.getByRole('button', { name: 'Done' }).click();
    await expect(instrumentDialog).toBeHidden();
  });
});

// PRD 0.3: a standard is an instrument of public facts with no provision tree
// (INV-08). The one standard is seeded for E2E only (Seed/E2ESeed.Library.cs,
// StandardInstrument and StandardObligation) and the organisation does not follow it,
// so its conformance duty is reached through "Show all items". Its instrument
// carries only its regime, which the organisation holds, so the inventory lists it among its regulations.
const STANDARD_INSTRUMENT = 'iso-iec-27001-2022';
const STANDARD_OBLIGATION = 'iso-iec-27001-2022-conformance';

test.describe('standards in the library @seb', () => {
  test.beforeEach(lockTenantAScope);
  test.afterEach(unlockTenantAScope);
  test("INV-S11: An edition of a standard is an instrument with public facts and no text", async ({ page }) => {
    // INV-S11 (INV-01, INV-02, INV-08). The API's bindingLevel and the single obligation
    // with no provision are proved by the backend's INV-S11 test; here, the screens.
    await signInAs(page, LOGINS.complianceOfficer);
    await openInstrument(page, STANDARD_INSTRUMENT);

    // "Standard" in the binding slot, as information, never "Guidance, comply or explain".
    // The level's label and the binding slot both read "Standard"; the third pill is the slot.
    const pills = headerPills(page);
    // The short name is the heading, so the pills begin with the level (INV-09).
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('ISO/IEC 27001:2022');
    await expect(pills).toHaveText(['Standard', 'Standard', 'International', 'AI and ICT']);
    await expect(pills.nth(0)).toHaveAttribute('data-pill', 'information');
    await expect(pills.nth(1)).toHaveAttribute('data-pill', 'information');
    await expect(pills.nth(2)).toHaveAttribute('data-pill', 'brand');

    // Public facts: the official reference, the publication date with its day precision
    // and "Standard" as the binding force. Library facts assert through a locator.
    const identity = page.locator('[data-identity-panel]');
    await expect(identity).toContainText('ISO/IEC 27001:2022');
    await expect(identity.getByText('In force from 25 Oct 2022')).toBeVisible();
    await expect(page.getByRole('link', { name: 'Source' })).toHaveAttribute('href', /^https:\/\//);

    // No provision tree: the text is licensed, and the catalogue is one link away.
    const licensed = page.locator('[data-provision-tree] [data-provisions-licensed]');
    await expect(licensed.getByText('The text of this standard is licensed and not held here.')).toBeVisible();
    const catalogue = licensed.getByRole('link', { name: "See it in the publisher's catalogue" });
    await expect(catalogue).toHaveAttribute('href', /^https:\/\//);
    await expect(catalogue).toHaveAttribute('rel', /noopener/);

    // The one conformance duty, through the inventory's outside view: the organisation does
    // not follow the standard, so it is absent until "Show all items", where its
    // row reads "Standard" and never "Guidance".
    await page.goto(`/inventory?group=none&regime=ai_ict&asOf=${AS_OF}`);
    const duty = page.locator(`[data-obligation="${STANDARD_OBLIGATION}"]`);
    await expect(page.locator('[data-obligation-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
    await expect(duty).toHaveCount(0);
    await page.getByRole('button', { name: 'Show all items' }).click();
    await expect(duty).toHaveAttribute('data-outside-footprint', '');
    await expect(duty.locator('[data-pill]').filter({ hasText: /^Standard$/ })).toHaveCount(1);
    await expect(duty.locator('[data-pill]').filter({ hasText: /^Guidance$/ })).toHaveCount(0);

    await duty.click();
    const header = page.locator(`[data-obligation="${STANDARD_OBLIGATION}"] [data-header-pills] [data-pill]`);
    await expect(header.filter({ hasText: /^Standard$/ })).toHaveCount(1);
    await expect(header.filter({ hasText: /^Guidance, comply or explain$/ })).toHaveCount(0);
  });
});

// PRD 0.4: a library record confirmed by agents is labelled machine-confirmed
// (INV-05, D-62, D-74). The seed (SeedLibraryJourneys in Seed/E2ESeed.Library.cs) has
// the watch sweeper propose a new wording of two records and the library
// confirmer, an independent agent, approve both; a library editor then
// re-verified the second against its source. No other journey names either.
const AGENT_CONFIRMED = 'obl-switch-documentation';
const REVERIFIED = 'obl-isk-approved-assets';
const REVERIFIER = 'Ida Holm';
const BOTH_AGENTS = 'proposed by watch-sweeper, confirmed by library-confirmer';

test.describe('machine-confirmed provenance @seb', () => {
  test("INV-S14: A record an agent confirmed reads as machine-confirmed", async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);

    // The inventory row reads machine-confirmed where the verified date would,
    // and the record a person re-verified since reads as that person's check.
    await openInventory(page);
    const agentRow = page.locator(`[data-obligation="${AGENT_CONFIRMED}"]`);
    await expect(agentRow).toContainText('Machine-confirmed');
    await expect(agentRow).toContainText(BOTH_AGENTS);
    const reverifiedRow = page.locator(`[data-obligation="${REVERIFIED}"]`);
    await expect(reverifiedRow).toContainText(/Verified \d{1,2} \w+ \d{4}/);
    await expect(reverifiedRow).not.toContainText('Machine-confirmed');

    // The card names both agents in the "Last verified" slot and no person;
    // the version row says the same, and so does "Show what changed".
    await openObligation(page, AGENT_CONFIRMED);
    const agentCard = page.url();
    const verified = page.locator('[data-provenance-panel] [data-last-verified]');
    await expect(verified).toHaveAttribute('data-machine-confirmed', '');
    await expect(verified).toHaveText(new RegExp(`^Machine-confirmed \\d{1,2} \\w+ \\d{4}: ${BOTH_AGENTS}$`));
    await expect(page.locator('[data-provenance-panel]')).not.toContainText(REVERIFIER);
    await expect(page.locator('[data-versions-panel] [data-version-row="2"] [data-machine-confirmed]')).toContainText(BOTH_AGENTS);
    await page.getByRole('button', { name: 'Show what changed' }).click();
    await expect(page.locator('[data-diff-banner] [data-machine-confirmed]')).toContainText(BOTH_AGENTS);

    // Re-verified by a person after the agents confirmed it: the stamp names
    // that person and the label gives way, while who approved the version stays.
    await openObligation(page, REVERIFIED);
    const reverifiedCard = page.url();
    await expect(verified).toHaveText(new RegExp(`\\d{4} by ${REVERIFIER}$`));
    await expect(verified).not.toHaveAttribute('data-machine-confirmed');
    await expect(page.locator('[data-versions-panel] [data-version-row="2"] [data-machine-confirmed]')).toContainText(BOTH_AGENTS);

    // Library updates: each change says an agent confirmed it, never a person.
    await page.goto('/inventory/updates');
    await expect(page.locator('[data-update-days]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
    for (const card of [agentCard, reverifiedCard]) {
      const href = new URL(card).pathname;
      const update = page.locator('[data-update-id]').filter({ has: page.locator(`h3 a[href="${href}"]`) }).first();
      await expect(update.locator('[data-machine-confirmed]')).toHaveText(`Machine-confirmed: ${BOTH_AGENTS}`);
    }
  });
});

// The organisation's own records (PRD 0.7, OWN-04): the duty its own agent filed for the seeded
// regulation and the approver approved (Seed/E2ESeed.Library.cs, OwnInstrument). Read only, so
// nothing here needs restoring.
test.describe("the bank's own records @seb", () => {
  test("INV-S15: The bank's own records read Private to us, and nothing changes when the library catches up", async ({ page }) => {
    // OWN-04, INV-07, AC-OWN1, on screen: the organisation's inventory lists the duty beside
    // the shared library as "Private to us", on its row and on its page. That an agent access
    // entry's answer leaves it out, and that nothing links it when the library catches up, are
    // the integration test's.
    await signInAs(page, LOGINS.reader);
    await page.goto(`/inventory?instrument=${SEEDED_OWN_INSTRUMENT}`);
    const own = page.locator(`[data-obligation="${SEEDED_OWN_OBLIGATION}"]`);
    await expect(own.getByText('Private to us', { exact: true })).toBeVisible();
    // The row is the link to its page, whose header carries the same marker.
    await own.click();
    await expect(page).toHaveURL(/\/inventory\/obligations\/[^/]+$/);
    await expect(page.locator(`[data-obligation="${SEEDED_OWN_OBLIGATION}"] [data-header-pills]`).getByText('Private to us', { exact: true })).toBeVisible();
    // Beside the shared library: a shared duty still reads in the same inventory, unmarked.
    await page.goto('/inventory?instrument=fffs-2017-2');
    await expect(page.locator(`[data-obligation="${RESEARCH}"]`)).toBeVisible();
    await expect(page.locator(`[data-obligation="${RESEARCH}"]`).getByText('Private to us', { exact: true })).toHaveCount(0);
  });
});
