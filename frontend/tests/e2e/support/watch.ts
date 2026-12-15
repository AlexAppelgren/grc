import type { Page } from '@playwright/test';

import { expect } from './api-guard';
import { type Person, stepUpIfAsked } from './sign-in';

// Helpers for the journeys that approve a vocabulary proposal in the console queue (VOC-S15's
// watch steps). Kept apart from support/watch-coverage.ts and support/watch-facts.ts so no
// helper file has two owners.

/** The console queue has settled when its rows or its empty state is on screen. */
export async function queueSettled(page: Page): Promise<void> {
  await expect(page.locator('[data-proposal-rows]').or(page.locator('[data-empty-state]')).first()).toBeVisible();
}

/**
 * Approves a vocabulary proposal from the console queue by its generated title ("Add X to
 * flag", "Change x on flag", "Merge x into y on flag") as `approver`, the person signed in on
 * `page`, with a fresh Entra ID step-up when the API asks for one. The journey declares that
 * first 403 with allowStepUp(). A vocabulary kind offers a plain Approve, never the
 * obligation-version correction form.
 */
export async function approveQueueProposal(page: Page, approver: Person, titleFragment: RegExp): Promise<void> {
  await page.goto('/console/queue');
  await queueSettled(page);
  await page.getByRole('link', { name: titleFragment }).click();
  await expect(page.getByRole('heading', { level: 1, name: titleFragment })).toBeVisible();

  const applied = page.locator('[data-proposal-applied]');
  const approve = page.getByRole('button', { name: 'Approve and apply' });
  await expect(applied.or(approve).first()).toBeVisible();
  if (await approve.isVisible()) {
    await approve.click();
    await stepUpIfAsked(page, approver, applied);
  }
  await expect(applied).toBeVisible();
}
