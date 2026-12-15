import type { Page } from '@playwright/test';

import { expect } from './api-guard';
import { type Person, stepUpIfAsked } from './sign-in';

// The organisation's own records (OWN-01 to OWN-04; J-12, PRO-S15, INV-S15), as the journeys
// reach them. The seed (backend-dotnet/src/ComplianceWatch.Api/Seed/E2ESeed.Library.cs and
// E2ESeed.Proposals.cs) leaves part 1 of one regulation of the organisation's own approved,
// its instrument and two duties, and two more parts of it waiting in the organisation's own
// queue, as its own agent reported them.

/** What the seeded regulation's research filed and the approver approved: its instrument and first duty. */
export const SEEDED_OWN_INSTRUMENT = 'own-lagen-om-vissa-kontanttjanster';
export const SEEDED_OWN_OBLIGATION = 'own-lagen-om-vissa-kontanttjanster-1';

/** The titles of the two instruments that wait in the organisation's own queue (PRO-S15): the first is approved, the second rejected. */
export const OWN_WAITING = ['SFS 2020:272, part 2', 'SFS 2020:272, part 3'] as const;

/** Approve the organisation's own proposal `proposalId` on its page, behind a fresh sign-in of `approver`. */
export async function approveOwnProposal(page: Page, approver: Person, proposalId: string): Promise<void> {
  await page.goto(`/private-records/${proposalId}`);
  await page.locator('[data-private-decision]').getByRole('button', { name: 'Approve', exact: true }).click();
  await page.getByRole('dialog', { name: /^Approve ".+"\?$/ }).getByRole('button', { name: 'Approve and confirm' }).click();
  // Settles on the prompt or the outcome, since a step-up moments ago may still count.
  const done = page.locator('[data-private-decided="approved"]');
  await stepUpIfAsked(page, approver, done);
  await expect(done).toHaveText('Approved. It is in our inventory as Private to us.');
}
