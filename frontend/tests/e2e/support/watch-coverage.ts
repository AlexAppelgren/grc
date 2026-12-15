import type { Page } from '@playwright/test';

import { expect } from './api-guard';

// Helpers for c5-e2e-watch-journeys-a (WAT-S1, WAT-S2, WAT-S9): the coverage log, a
// change's timeline and a feed row's pill order. Kept apart from support/watch.ts and
// support/watch-facts.ts so no helper file has two owners (chunk 5 plan rule 5).
//
// The literal names below are seeded data (backend/apps/shared/e2e_seed.py,
// `EXPECTED_CHUNK5_WATCH`), not catalog copy, so they are matched as data rather than
// looked up by a translated label.
export const CHUNK5_WATCH = {
  timelineChange: 'chg-e2e-c5-timeline',
  obligationsChange: 'chg-e2e-c5-obligations',
  paymentsChange: 'chg-e2e-c5-payments',
  curationChange: 'chg-e2e-c5-curation',
  healthySource: 'EUR-Lex legal database (E2E)',
  failingSource: 'Open web sweep, payments (E2E)',
  failingSourceError: '502 from the publisher after three retries',
} as const;

/** The feed has settled when its rows or its empty state is on screen. */
export async function openWatchFeed(page: Page): Promise<void> {
  await page.goto('/watch');
  await expect(page.locator('[data-change-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
}

/** Opens a change's page from the feed, by the row carrying this stable key. */
export async function openChangeByStableKey(page: Page, stableKey: string): Promise<void> {
  await openWatchFeed(page);
  const row = page.locator(`[data-change="${stableKey}"]`);
  await row.click();
  await expect(page.locator(`[data-change="${stableKey}"]`)).toBeVisible();
}

/** A console Sources row, found by the source's name: `data-source-id` carries its id, which is not fixed. */
export function consoleSourceRow(page: Page, name: string) {
  return page.locator('[data-source-id]').filter({ has: page.getByRole('heading', { name, exact: true }) });
}
