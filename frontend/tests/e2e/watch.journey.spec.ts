import type { Page } from '@playwright/test';

import { expect, test } from './support/api-guard';
import { seededDateText, seededMonthText, seededQuarterText } from './support/dates';
import { allowStepUp, LOGINS, signInAs, signOut, stepUpIfAsked } from './support/sign-in';
import { followStandard, lockTenantAScope, unlockTenantAScope } from './support/tenant-scope';
import { CHUNK5_WATCH, consoleSourceRow, openChangeByStableKey, openWatchFeed } from './support/watch-coverage';
import { openChangeFromFeed } from './support/watch-facts';

// watch: the @e2e scenarios from backend/apps/watch/app.md, on the SEB edition's stack. There is
// one organisation, so the steps that read another bank's copy are gone: what a person
// confirms for the library is read back by the organisation's own officer.
//
// The dates are the seed's (Seed/E2ESeed.Watch.cs): the organisation's today plus a fixed
// number of days, at the precision the source stated, and a confirmation's date is matched by
// its shape, so no answer changes as the calendar moves.
const TIMELINE = { consultationOffset: -280, adoptedOffset: -180, inForceOffset: 100 };

test.describe('watch journeys @seb', () => {
  test('WAT-S1: The source registry and coverage log show what was checked and with what result', async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await page.goto('/watch?tab=coverage');
    const coverage = page.locator('[data-source-coverage]');
    await expect(coverage).toBeVisible();

    const healthy = coverage.locator(`[data-source="${CHUNK5_WATCH.healthySource}"]`);
    await expect(healthy).toBeVisible();
    await expect(healthy).not.toHaveAttribute('data-stale', '');
    await expect(healthy.getByText('Checked', { exact: true })).toBeVisible();

    // The later, failing check is what the console's "Source coverage" shows
    // as stale, with the failing check itself named beside it.
    const failing = coverage.locator(`[data-source="${CHUNK5_WATCH.failingSource}"]`);
    await expect(failing).toHaveAttribute('data-stale', '');
    await expect(failing.getByText('Fetch failed', { exact: true })).toBeVisible();
    await expect(failing.locator('[data-last-error]')).toHaveText(CHUNK5_WATCH.failingSourceError);

    await signOut(page);
    await signInAs(page, LOGINS.editor);
    await page.goto('/console/sources');
    await expect(page.getByRole('heading', { level: 1, name: 'Sources' })).toBeVisible();
    const failingRow = consoleSourceRow(page, CHUNK5_WATCH.failingSource);
    await expect(failingRow.getByText('Stale', { exact: true })).toBeVisible();
    await expect(failingRow.getByText(CHUNK5_WATCH.failingSourceError)).toBeVisible();
  });

  test('WAT-S2: One record per reform carries a timeline with partial dates', async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openChangeByStableKey(page, CHUNK5_WATCH.timelineChange);

    // The consultation was stated to the month, the adoption to the day and the entry into
    // force to the quarter, and each is shown at that precision and no finer.
    const timeline = page.locator('[data-change-timeline]');
    await expect(timeline.getByText(seededMonthText(TIMELINE.consultationOffset), { exact: true })).toBeVisible();
    await expect(timeline.getByText(seededDateText(TIMELINE.adoptedOffset), { exact: true })).toBeVisible();
    await expect(timeline.getByText(seededQuarterText(TIMELINE.inForceOffset), { exact: true })).toBeVisible();
    await signOut(page);

    // Again in Swedish: the same three dates, at the precision the source stated, in the
    // reader's own language (LOGINS.readerSv's own locale is Swedish).
    await signInAs(page, LOGINS.readerSv);
    await openChangeByStableKey(page, CHUNK5_WATCH.timelineChange);
    const timelineSv = page.locator('[data-change-timeline]');
    await expect(timelineSv.getByText(seededMonthText(TIMELINE.consultationOffset, 'sv'), { exact: true })).toBeVisible();
    await expect(timelineSv.getByText(seededDateText(TIMELINE.adoptedOffset, 'sv'), { exact: true })).toBeVisible();
    await expect(timelineSv.getByText(seededQuarterText(TIMELINE.inForceOffset, 'sv'), { exact: true })).toBeVisible();
  });

  // WAT-S4 spends the seeded state it drives: a confirmation is undone only by a person's
  // correction, never put back, so a retry would meet facts the first attempt confirmed and
  // fail for that rather than for the real cause. Like WAT-S6 and WAT-S7 below, it never
  // retries. It confirms the curation change alone (`chg-e2e-c5-curation`), which no other
  // journey reads or corrects.
  test.describe('what a person confirms for the library', () => {
    test.describe.configure({ retries: 0 });

    test("WAT-S4: Types, flags and scope come from vocabularies and stay suggestions until confirmed", async ({ page, apiGuard }) => {
      // The first confirmation answers 403 step_up_required, which opens the prompt for a
      // fresh Entra ID sign-in; stepUpIfAsked() answers it.
      allowStepUp(apiGuard, /\/changes\/[^/]+\/confirmation$/);

      // Given an agent classified a change: the organisation reads the type as the agent's suggestion,
      // the flag and the scope as brand pills, and has no control that would confirm one,
      // because they are library facts.
      await signInAs(page, LOGINS.complianceOfficer);
      const changeId = await openChangeFromFeed(page, CHUNK5_WATCH.curationChange);
      const classification = page.locator('[data-change-classification]');
      await expect(classification.getByText('suggested', { exact: true }).first()).toBeVisible();
      await expect(classification.locator('[data-pill="notice"]')).toHaveCount(1);
      await expect(classification.locator('[data-pill="brand"]')).toHaveCount(2);
      await expect(classification.getByRole('button')).toHaveCount(0);
      await signOut(page);

      // Each fact names the agent that suggested it, the type with the agent's confidence.
      await signInAs(page, LOGINS.editor);
      await page.goto(`/console/change-facts/${changeId}`);
      const typeFact = page.locator('[data-fact="Change type"]');
      const flagsFact = page.locator('[data-fact="Flags"]');
      const scopeFact = page.locator('[data-fact="Scope"]');
      await expect(typeFact.getByText(/^Suggested by watch-sweeper, confidence 0\.\d{2}$/)).toBeVisible();
      await expect(flagsFact.getByText(/^Suggested by watch-sweeper, confidence 0\.\d{2}$/)).toBeVisible();

      // When a person holding proposals.review confirms the type, with a fresh Entra ID step-up
      const byAPerson = 'Confirmed by a person for the library';
      await typeFact.getByRole('button', { name: 'Confirm' }).click();
      await stepUpIfAsked(page, LOGINS.editor, typeFact.getByText(byAPerson, { exact: true }));
      // Then it reads confirmed by a person, never machine-confirmed, and offers nothing more.
      await expect(typeFact.getByRole('button', { name: 'Confirm' })).toHaveCount(0);
      await expect(typeFact.getByText(/Machine-confirmed/)).toHaveCount(0);

      // And the rest in one go: the flag and the scope term, the term named by its id.
      await expect(scopeFact.getByRole('button', { name: 'Confirm' })).toBeVisible();
      await page.getByRole('button', { name: 'Confirm the rest' }).click();
      await stepUpIfAsked(page, LOGINS.editor, scopeFact.getByText(byAPerson, { exact: true }));
      await expect(flagsFact.getByText(byAPerson, { exact: true })).toBeVisible();
      await expect(page.getByRole('button', { name: /^Confirm/ })).toHaveCount(0);
      await expect(page.locator('[data-pill="positive"]').filter({ hasText: 'Confirmed' })).toBeVisible();
      await signOut(page);

      // Then the organisation reads the classification without the agent's marker: its feed
      // row carries neither the suggestion nor a machine's label, and its change page marks
      // only the urgency as suggested, which stays the organisation's own call on its case.
      await signInAs(page, LOGINS.complianceOfficer);
      await page.goto('/watch?scope=all');
      const row = page.locator(`a[data-change="${CHUNK5_WATCH.curationChange}"]`);
      await expect(row).toBeVisible();
      await expect(row.locator('[data-pill]').filter({ hasText: 'Suggested by the agent' })).toHaveCount(0);
      await expect(row.locator('[data-pill]').filter({ hasText: 'Machine-confirmed' })).toHaveCount(0);
      await page.goto(`/watch/${changeId}`);
      const confirmed = page.locator('[data-change-classification]');
      await expect(confirmed.getByText('suggested', { exact: true })).toHaveCount(1);
      await expect(confirmed.locator('[data-machine-confirmed]')).toHaveCount(0);
    });
  });

  // Both journeys below spend the seeded state they drive: a confirmed "So what?" and a
  // decided link cannot be put back to undecided through any route, by design. A retry
  // would run against what the first attempt already decided and fail for that, not for the
  // real cause, so, like the member ADM-S2 spends, they never retry: the first failure is
  // the real one. They share one change and touch different parts of the organisation's
  // case, so they may run side by side.
  test.describe('what the organisation decides on its own case', () => {
    test.describe.configure({ retries: 0 });

    test("WAT-S6: Links to affected obligations carry a confidence, and the library and the bank decide separately", async ({ page }) => {
      // The library's half: an agent of another definition confirmed the first link for the
      // shared library. No screen drives an agent's machine identity, so the seed made that
      // confirmation as the library confirmer (Seed/E2ESeed.Watch.cs), and this journey reads
      // it as each reader sees it. That both of the organisation's decisions are audited is
      // asserted by the .NET suite's WAT-S6 test: the audit log's record-kind filter offers
      // no case kind, and an unfiltered log is shared with every parallel journey.
      const machineConfirmed = 'Machine-confirmed';
      const bothAgents = /^Machine-confirmed: suggested by watch-sweeper, confirmed by library-confirmer$/;

      // The console reads the library's link as a machine's confirmation, naming both
      // agents, and never as a person's.
      await signInAs(page, LOGINS.editor);
      await page.goto('/console/change-facts');
      await expect(page.locator('[data-change-facts-list]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
      await page.getByRole('link', { name: /ICT third-party risk reporting/ }).click();
      const consoleLinks = page.locator('[data-obligation-links]');
      const consoleConfirmed = consoleLinks.locator('[data-obligation-id]').filter({ has: page.getByText(bothAgents) });
      await expect(consoleConfirmed).toHaveCount(1);
      await expect(consoleConfirmed.locator('[data-pill="information"]').filter({ hasText: machineConfirmed })).toBeVisible();
      await expect(page.getByText('Confirmed by a person for the library', { exact: true })).toHaveCount(0);
      await signOut(page);

      await signInAs(page, LOGINS.complianceOfficer);
      const changeId = await openChangeFromFeed(page, CHUNK5_WATCH.obligationsChange);

      // Each link is found by what it is, never by its title: titles are library rows.
      const panel = page.locator('[data-change-obligations]');
      const libraryConfirmed = panel.locator('[data-obligation]').filter({ has: page.getByText(bothAgents) });
      const suggestion = panel.locator('[data-obligation]').filter({ has: page.getByText(/^Suggested, \d+% match$/) });
      await expect(libraryConfirmed).toHaveCount(1);
      await expect(suggestion).toHaveCount(1);
      await expect(libraryConfirmed.getByText(machineConfirmed, { exact: true })).toBeVisible();
      const first = (await libraryConfirmed.getAttribute('data-obligation')) ?? '';
      const second = (await suggestion.getAttribute('data-obligation')) ?? '';
      const link = (obligationId: string) => panel.locator(`[data-obligation="${obligationId}"]`);
      // Nothing is decided for the organisation yet, so both offer the organisation's own two answers.
      await expect(link(first).getByRole('button', { name: 'Confirm link' })).toBeVisible();
      await expect(link(second).getByRole('button', { name: 'Not related' })).toBeVisible();

      // When a compliance officer accepts the first on the organisation's case
      await link(first).getByRole('button', { name: 'Confirm link' }).click();
      await expect(link(first)).toHaveAttribute('data-case-decision', 'accepted');
      await expect(link(first).getByText(/^Confirmed for us, .+ \d{4}$/)).toBeVisible();
      await expect(link(first).getByRole('button')).toHaveCount(0);

      // And removes the second: it is hidden from the organisation's change page
      await link(second).getByRole('button', { name: 'Not related' }).click();
      await expect(link(second)).toHaveCount(0);

      // Both are stored on the case, not only drawn: a fresh read says the same.
      await page.reload();
      await expect(link(first)).toHaveAttribute('data-case-decision', 'accepted');
      await expect(link(second)).toHaveCount(0);

      // And the obligation shows "1 open change": its card lists this change, with the
      // machine's label on its classification, and counts the organisation's open work on it.
      await link(first).getByRole('link').click();
      await expect(page).toHaveURL(new RegExp(`/inventory/obligations/${first}$`));
      const related = page.locator('[data-related-changes]');
      await expect(related.getByText('1 open change', { exact: true })).toBeVisible();
      const relatedRow = related.locator(`[data-related-change="${CHUNK5_WATCH.obligationsChange}"]`);
      await expect(relatedRow.locator('[data-pill="information"]').filter({ hasText: machineConfirmed })).toBeVisible();

      // And no library row changed: the console still reads the first link as the
      // independent agent confirmed it and the second as a suggestion, whatever the
      // organisation decided on its own case.
      await signOut(page);
      await signInAs(page, LOGINS.editor);
      await page.goto(`/console/change-facts/${changeId}`);
      const library = page.locator('[data-obligation-links]');
      await expect(library.locator('[data-obligation-id]')).toHaveCount(2);
      await expect(library.locator('[data-obligation-id]').filter({ has: page.getByText(bothAgents) })).toHaveCount(1);
    });

    test("WAT-S7: The \"So what?\" is AI-drafted until a person confirms or rewrites it per tenant", async ({ page }) => {
      await signInAs(page, LOGINS.complianceOfficer);
      await openChangeFromFeed(page, CHUNK5_WATCH.obligationsChange);

      // Given a change whose registering run filed a drafted "So what?" with it: this
      // bank's copy carries the AI label and names the agent that drafted it.
      const soWhat = page.locator('[data-so-what]');
      await expect(soWhat.getByText('Drafted by AI, not yet confirmed by a person')).toBeVisible();
      await expect(soWhat.getByText(/^Drafted by .+, which read this change$/)).toBeVisible();
      await expect(soWhat).not.toHaveAttribute('data-so-what-confirmed');
      const draft = await soWhat.locator('[data-so-what-text]').innerText();

      // When the compliance officer chooses "Confirm wording"
      await soWhat.getByRole('button', { name: 'Confirm wording' }).click();
      // Then the organisation's copy is confirmed with its time, and the words stay the draft's
      await expect(soWhat).toHaveAttribute('data-so-what-confirmed', '');
      await expect(soWhat.getByText('Drafted by AI, not yet confirmed by a person')).toHaveCount(0);
      await expect(soWhat.getByText(/^Confirmed .+ \d{4}$/)).toBeVisible();
      await expect(soWhat.locator('[data-so-what-text]')).toHaveText(draft);
      await expect(soWhat.getByRole('button', { name: 'Confirm wording' })).toHaveCount(0);

      // Or rewrites and chooses "Save and confirm": the organisation's own words replace the draft
      const ours = 'Check the ICT register against every third-party arrangement before the standards apply.';
      await soWhat.getByRole('button', { name: 'Rewrite' }).click();
      const box = page.getByRole('textbox', { name: 'So what?' });
      await expect(box).toHaveValue(draft);
      await box.fill(ours);
      await page.getByRole('button', { name: 'Save and confirm' }).click();
      await expect(page.locator('[data-so-what] [data-so-what-text]')).toHaveText(ours);
      await expect(page.locator('[data-so-what]')).toHaveAttribute('data-so-what-confirmed', '');

      // Stored, not only drawn: a fresh read says the same.
      await page.reload();
      await expect(page.locator('[data-so-what] [data-so-what-text]')).toHaveText(ours);
      await expect(page.locator('[data-so-what]').getByText('Drafted by AI, not yet confirmed by a person')).toHaveCount(0);
    });
  });

  test.fixme("WAT-S8: A tenant requests a source and private sources stay private", async () => {
    // not built on the .NET stack: the API holds no source requests yet (WAT-06; watch/app.md, WAT-S8).
  });

  test('WAT-S9: The change row renders its pills in the fixed slot order', async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openWatchFeed(page);

    // Seeded with urgency "within_3_months" rather than the card's own "Act
    // now" example: the same rule is proven either way, because the tone
    // comes from the ordinal and never from a string the row carries
    // (NFR-S10). The type and the flag are unconditionally suggestions here
    // (the change's own origin is an agent's), which is the fourth pill.
    const row = page.locator(`[data-change="${CHUNK5_WATCH.timelineChange}"]`);
    await expect(row).toBeVisible();
    const pills = row.locator('[data-pill]');
    await expect(pills).toHaveCount(4);
    await expect(pills.nth(0)).toHaveAttribute('data-pill', 'notice');
    await expect(pills.nth(1)).toHaveAttribute('data-pill', 'warning');
    await expect(pills.nth(2)).toHaveAttribute('data-pill', 'brand');
    await expect(pills.nth(3)).toHaveAttribute('data-pill', 'information');

    // The header adds the workflow status; the row never repeats it as a
    // pill, and the authority and date are plain meta text beside the pills.
    await expect(row.getByText('Needs triage', { exact: true })).toBeVisible();
    await expect(row.locator('[data-pill]').filter({ hasText: 'Needs triage' })).toHaveCount(0);
    // The authority's name is seeded data, not catalog copy, so it is matched
    // by pattern rather than a quoted literal (copy-drift-check.mjs).
    await expect(row.getByText(/Finansinspektionen/)).toBeVisible();
  });
});

// WAT-S10: a new edition of a standard reaches the organisation only while it follows the
// standard (WAT-07, CAS-01, AC-FP3). The organisation follows no standard as seeded, so this
// journey adds ISO/IEC 27001 to the regulatory scope the way people do, a request by the
// compliance officer that the approver approves with a fresh Entra ID step-up, and takes it
// out again through the same door, on failure too. The scope is one record every journey
// shares, so it runs under the scope lock. The end of the transition is the seed's: the
// organisation's today plus 400 days.
const STANDARD_CHANGE = { stableKey: 'chg-e2e-iso-27001-amendment', title: 'ISO/IEC 27001 amendment', transitionOffsetDays: 400 };

test.describe('standards revisions @seb', () => {
  test.beforeEach(lockTenantAScope);
  test.afterEach(unlockTenantAScope);
  test("WAT-S10: A new edition of a standard is one change, and only tenants that follow it see it", async ({ page, browser, apiGuard }, testInfo) => {
    test.slow();
    const transitionEnds = seededDateText(STANDARD_CHANGE.transitionOffsetDays);
    const standardRow = page.locator(`[data-change="${STANDARD_CHANGE.stableKey}"]`);
    await signInAs(page, LOGINS.complianceOfficer);

    // The organisation follows no standard: neither its feed nor its roadmap has the change.
    await openFeed(page, '?tab=all');
    await expect(standardRow).toHaveCount(0);
    await page.goto('/roadmap');
    await expect(page.locator('[data-roadmap-roster]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
    await expect(page.getByText(STANDARD_CHANGE.title)).toHaveCount(0);

    const scope = await followStandard(page, browser, apiGuard, testInfo);
    try {
      // Now it follows ISO/IEC 27001: the one change is in its feed, and the end of the
      // transition is on its roadmap.
      await scope.follow();
      await openFeed(page, '?tab=all');
      await expect(standardRow).toHaveCount(1);
      // The roadmap reads the verdict stored on the case, which the worker recomputes once
      // the approval is delivered, so it is read again until the card is there.
      const card = page.locator('[data-roadmap-roster]').getByRole('button', { name: new RegExp(STANDARD_CHANGE.title) });
      await expect(async () => {
        await page.goto('/roadmap');
        await expect(card).toBeVisible({ timeout: 2_000 });
      }).toPass({ timeout: 30_000 });
      await expect(card.getByText(transitionEnds, { exact: true })).toBeVisible();
    } finally {
      await scope.restore();
    }

    // And once it no longer follows the standard, the change is gone from both again.
    await openFeed(page, '?tab=all');
    await expect(standardRow).toHaveCount(0);
  });
});

// ---------------------------------------------------------------------------
// The watch feed screen (chunk 5, /watch). These journeys drive the screen
// itself against the real feed read; the scenarios above belong to the two
// journey tasks that own them, and are left alone.
// ---------------------------------------------------------------------------

/** The feed has settled when its rows or one of its empty states is on screen. */
async function openFeed(page: Page, search = ''): Promise<void> {
  await page.goto(`/watch${search}`);
  await expect(page.locator('[data-change-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
}

function tab(page: Page, name: RegExp) {
  return page.getByRole('tab', { name });
}

async function noHorizontalScroll(page: Page): Promise<void> {
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
}

test.describe('the watch feed @seb', () => {
  test.afterEach(unlockTenantAScope);

  test('a compliance officer opens Watch and finds the tabs, the filters and where the feed stands', async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openFeed(page);

    await expect(page.getByRole('heading', { level: 1, name: 'Watch' })).toBeVisible();
    await expect(page.getByText('Changes the agents found, waiting for a person to decide')).toBeVisible();
    // The triage tab carries its count, and the count comes from the route
    // the rows come from: the screen never counts a page of twenty itself.
    await expect(tab(page, /^Needs triage \(\d+\)$/)).toBeVisible();
    for (const name of [/^In progress$/, /^Closed$/, /^Dismissed$/]) {
      await expect(tab(page, name)).toBeVisible();
    }
    await expect(tab(page, /^Needs triage/)).toHaveAttribute('aria-selected', 'true');

    const filters = page.locator('[data-watch-filters]');
    await expect(filters.getByRole('combobox', { name: 'Regime' })).toBeVisible();
    await expect(filters.getByRole('combobox', { name: 'Change type' })).toBeVisible();
    await expect(filters.getByRole('combobox', { name: 'Urgency' })).toBeVisible();
    await expect(filters.getByRole('searchbox', { name: 'Search these changes' })).toBeVisible();
    // The regime filter's options are the taxonomy's own rows, read when the
    // reader reaches the filter rather than with the page, so the read behind
    // it really answered.
    await filters.getByRole('combobox', { name: 'Regime' }).focus();
    await expect(filters.getByRole('combobox', { name: 'Regime' }).getByRole('option')).not.toHaveCount(1);
  });

  test('the footprint filter holds one value, and the scope the reader chose travels in the address', async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openFeed(page);

    const scope = page.getByRole('group', { name: 'Scope' });
    await expect(scope.getByRole('button', { name: 'In our scope' })).toHaveAttribute('aria-pressed', 'true');
    await scope.getByRole('button', { name: 'Markets we watch' }).click();
    await expect(page).toHaveURL(/scope=watched/);
    await expect(scope.getByRole('button', { name: 'Markets we watch' })).toHaveAttribute('aria-pressed', 'true');
    // One value, never a pair: choosing one lets the others go.
    await expect(scope.getByRole('button', { name: 'In our scope' })).toHaveAttribute('aria-pressed', 'false');
    await expect(scope.getByRole('button', { name: 'Show outside our scope' })).toHaveAttribute('aria-pressed', 'false');

    await scope.getByRole('button', { name: 'Show outside our scope' }).click();
    await expect(page).toHaveURL(/scope=all/);
    await expect(page.locator('[data-change-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
  });

  test('a phrase the reader types is sent to the feed and never written into the address', async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openFeed(page);

    const asked = page.waitForRequest((request) => request.url().includes('/api/v1/changes') && request.url().includes('q=reconciliation'));
    await page.getByRole('searchbox', { name: 'Search these changes' }).fill('reconciliation');
    await page.getByRole('button', { name: 'Search' }).click();
    await asked;
    // What someone typed is the organisation's own words: it reaches the read and
    // stops there, never the browser's history (playbook 4.7).
    await expect(page).toHaveURL(/\/watch$/);
    await expect(page.getByText('Nothing matches these filters')).toBeVisible();
    await page.getByRole('link', { name: 'Clear filters' }).click();
    await expect(page.getByRole('searchbox', { name: 'Search these changes' })).toHaveValue('');
  });

  test('each tab answers for itself, and an empty one says so rather than looking broken', async ({ page }) => {
    // The case journeys close and dismiss cases while this runs, so no tab is empty at every
    // moment: each tab here shows its rows or says it is empty. The empty tab's own words are
    // CAS-S3's to prove, on the Dismissed tab before it dismisses anything.
    await signInAs(page, LOGINS.complianceOfficer);
    await openFeed(page);

    await tab(page, /^Closed/).click();
    await expect(page).toHaveURL(/tab=closed/);
    await expect(tab(page, /^Closed/)).toHaveAttribute('aria-selected', 'true');
    // The triage tab has its own words and its own next step.
    await expect(page.getByText('Nothing in this tab').or(page.locator('[data-change-rows]')).first()).toBeVisible();

    await tab(page, /^Needs triage/).click();
    await expect(page).toHaveURL(/\/watch$/);
    await expect(page.getByText('Nothing needs triage').or(page.locator('[data-change-rows]')).first()).toBeVisible();
  });

  test('a reader arriving at a scope with nothing in it is shown the way back', async ({ page }) => {
    // The organisation watches no market as seeded, so its "Markets we watch" is empty
    // rather than quietly showing the ordinary feed under another name. FP-S13 and FP-S15
    // (taxonomy.journey.spec.ts) watch Denmark for their length, so this takes its turn.
    await lockTenantAScope();
    await signInAs(page, LOGINS.complianceOfficer);
    await openFeed(page, '?scope=watched');

    await expect(page.getByText('Nothing matches these filters')).toBeVisible();
    await page.getByRole('link', { name: 'Clear filters' }).click();
    await expect(page).toHaveURL(/\/watch$/);
    await expect(page.getByRole('group', { name: 'Scope' }).getByRole('button', { name: 'In our scope' })).toHaveAttribute('aria-pressed', 'true');
  });

  // One sign-in for all six views: a sign-in is the most expensive thing a journey does.
  test('the feed holds its shape at every width, in both themes', async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);

    for (const [width, height] of [
      [390, 844],
      [820, 1180],
      [1280, 900],
    ] as const) {
      for (const scheme of ['light', 'dark'] as const) {
        await page.emulateMedia({ colorScheme: scheme });
        await page.setViewportSize({ width, height });
        await openFeed(page);

        await expect(page.getByRole('heading', { level: 1, name: 'Watch' })).toBeVisible();
        await expect(tab(page, /^Needs triage/)).toBeVisible();
        await expect(page.locator('[data-watch-filters]')).toBeVisible();
        await expect(page.getByRole('group', { name: 'Scope' })).toBeVisible();
        // The theme the page really rendered in, not the one we asked for.
        expect(await page.evaluate(() => document.documentElement.classList.contains('dark'))).toBe(scheme === 'dark');
        await noHorizontalScroll(page);
      }
    }
  });

  // "The Coverage tab lists each source with its last check and its stale marker" was
  // retired here on 2026-09-23 rather than un-fixme'd: WAT-S1 above drives exactly that
  // tab against the real registry (the healthy source checked, the failing one stale with
  // its error named), so a second journey would only repeat it at the cost of a sign-in.

  test('a change row carries its pills, its So what and its key date', async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openFeed(page);

    // The timeline change: the organisation confirmed its "So what?" in the seed and no journey
    // writes it, so the row carries the bank's settled wording without the AI label.
    const row = page.locator(`[data-change="${CHUNK5_WATCH.timelineChange}"]`);
    await expect(row.locator('[data-pill]').first()).toHaveAttribute('data-pill', 'notice');
    await expect(row.getByText('So what?', { exact: true })).toBeVisible();
    await expect(row.getByText('Drafted by AI, not yet confirmed by a person')).toHaveCount(0);
    // The key date at the precision the source stated, a quarter and never a day.
    await expect(row.getByText(`In force ${seededQuarterText(TIMELINE.inForceOffset)}`, { exact: true })).toBeVisible();
  });
});

// ---------------------------------------------------------------------------
// The change page (chunk 5, /watch/[changeId]): the address itself, and the
// page whole against `c5-seed-watch`'s timeline change, which no journey
// writes. What the organisation decides on its own case is WAT-S6 and WAT-S7 above.
// ---------------------------------------------------------------------------

test.describe('the change page @seb', () => {
  test('an address with no change behind it says so, and offers the way back', async ({ page, apiGuard }) => {
    // The read really answers 404: a change nobody registered and a change
    // one that is not theirs to read are the same answer, so no id can be probed for.
    apiGuard.allow(/\/api\/v1\/changes\//, 404, 'no change has this id, which is what this journey drives');
    await signInAs(page, LOGINS.complianceOfficer);

    await page.goto('/watch/00000000-0000-4000-8000-000000000000');
    await expect(page.getByRole('heading', { level: 1, name: 'Not found' })).toBeVisible();
    await expect(page.getByText('There is nothing at this address in your organisation.')).toBeVisible();

    await page.getByRole('link', { name: 'Back to Watch' }).click();
    await expect(page).toHaveURL(/\/watch$/);
    await expect(page.locator('[data-change-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
  });

  test('a change page carries its header, timeline, documents and obligations', async ({ page }) => {
    await signInAs(page, LOGINS.complianceOfficer);
    await openChangeFromFeed(page, CHUNK5_WATCH.timelineChange);

    // The header: the type first, as a notice, and the case's status as information.
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    await expect(page.locator('[data-pill]').first()).toHaveAttribute('data-pill', 'notice');
    await expect(page.getByText('Needs triage', { exact: true })).toHaveAttribute('data-pill', 'information');

    // The organisation confirmed the wording, so it carries no AI label; a person with
    // cases.work may still rewrite it, and is never asked to confirm it twice.
    const soWhat = page.locator('[data-so-what]');
    await expect(soWhat).toHaveAttribute('data-so-what-confirmed', '');
    await expect(soWhat.getByRole('button', { name: 'Rewrite' })).toBeVisible();
    await expect(soWhat.getByRole('button', { name: 'Confirm wording' })).toHaveCount(0);

    // The timeline, the page it was found on (opened safely, as text), the obligations it
    // affects (none are linked to this one) and the record's own stable key.
    await expect(page.locator('[data-change-timeline]')).toBeVisible();
    const document = page.locator('[data-change-documents] [data-document]').first().getByRole('link');
    await expect(document).toHaveAttribute('rel', 'noopener noreferrer');
    await expect(document).toHaveAttribute('target', '_blank');
    await expect(page.getByText('No obligation is linked yet')).toBeVisible();
    await expect(page.locator('code', { hasText: CHUNK5_WATCH.timelineChange })).toBeVisible();
  });

  // "The So what reads as a draft until the organisation confirms it" was retired here on
  // 2026-09-23 rather than un-fixme'd: WAT-S7 above drives that path end to end, a draft
  // with its label, confirmed and then rewritten by the organisation.
});
