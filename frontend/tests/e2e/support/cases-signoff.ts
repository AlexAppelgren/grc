import type { Download, Locator, Page } from '@playwright/test';

import { expect, type ApiGuard } from './api-guard';
import { openCase as openCaseByKey } from './cases-work';
import { allowStepUp, LOGINS, type Person, stepUp } from './sign-in';

// Helpers for the sign-off journeys and J-3 (CAS-S8 to CAS-S11, CAS-S15). Each journey spends
// a case of its own from the seed (backend-dotnet, Seed/E2ESeed.Cases.cs), so journeys running
// side by side never share one. A signed-off case can never be reopened (the state machine's
// closed is final), so a second run settles on the state the first reached rather than
// restoring it.

export interface SeededCase {
  stableKey: string;
  title: string;
}

// `CaseJourneys` in the seed, by journey.
export const CASES = {
  s8: { stableKey: 'chg-e2e-case-signoff-guards', title: 'Riksgälden fixes the government borrowing rate used for ISK and KF tax' },
  s9: { stableKey: 'chg-e2e-case-self-signoff', title: 'FI amends the rules on client categorisation' },
  s10: { stableKey: 'chg-e2e-case-signoff', title: 'ESMA updates its guidelines on product governance' },
  s11: { stableKey: 'chg-e2e-case-file', title: 'FI adopts new rules on reporting best execution' },
  j3: { stableKey: 'chg-e2e-case-j3', title: 'FI consults on sustainability preferences in the suitability assessment' },
} as const satisfies Record<string, SeededCase>;

// The seeded people's display names (the roster).
export const NAMES = {
  owner: LOGINS.owner.name,
  approver: LOGINS.approver.name,
  ownerApprover: LOGINS.ownerApprover.name,
} as const;

const APPROVE = /\/api\/v1\/changes\/[^/]+\/signoff\/approve$/;

/** The case panels have settled when the panels of a known category are on screen. */
export function casePanels(page: Page): Locator {
  return page.locator('[data-case-panels]');
}

/**
 * Opens the change page of a seeded case. The feed's tabs list a case by its category, which
 * the journeys move, so the case is found by its stable key in the signed-in person's own
 * feed read and its page opened in the UI.
 */
export async function openCase(page: Page, seeded: SeededCase): Promise<void> {
  await openCaseByKey(page, seeded.stableKey);
  await expect(page.locator(`[data-change="${seeded.stableKey}"]`)).toBeVisible();
}

/** A small, well-formed PDF, the evidence J-3 attaches. */
export function evidencePdf(name: string): { name: string; mimeType: string; buffer: Buffer } {
  const body = `%PDF-1.4\n% J-3 evidence: ${name}\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n`;
  return { name, mimeType: 'application/pdf', buffer: Buffer.from(body) };
}

/**
 * "Sign off and close" on a case waiting for sign-off, as `person`, who is signed in on the
 * page. The first attempt answers 403 `step_up_required`, which opens the prompt for a fresh
 * Entra ID sign-in; the api client sends the approval once more after it. Resolves with the
 * approval's final answer.
 */
export async function signOffAndClose(page: Page, apiGuard: ApiGuard, person: Person): Promise<{ status: number; body: { id?: string; code?: string } }> {
  allowStepUp(apiGuard, APPROVE);
  const answered = page.waitForResponse((r) => APPROVE.test(new URL(r.url()).pathname) && r.status() !== 403);
  await page.locator('[data-signoff-panel="signoff"]').getByRole('button', { name: 'Sign off and close' }).click();
  await stepUp(page, person);
  const response = await answered;
  return { status: response.status(), body: (await response.json()) as { id?: string; code?: string } };
}

/** Opens "Show case file" and returns the dialog once the text is in. */
export async function showCaseFile(page: Page): Promise<Locator> {
  await page.locator('[data-case-file-panel]').getByRole('button', { name: 'Show case file' }).click();
  const dialog = page.getByRole('dialog', { name: 'Case file' });
  await expect(dialog.locator('[data-case-file-text]')).toBeVisible();
  return dialog;
}

/** The case file's lines as the screen shows them: each heading and each line, in order. */
export async function caseFileLines(dialog: Locator): Promise<string[]> {
  const lines = await dialog.locator('[data-case-file-text] h3, [data-case-file-text] p').allTextContents();
  return lines.map((line) => line.trim()).filter((line) => line !== '');
}

/** A downloaded case file's lines, the headings' underlines and the blank lines left out, as the screen sets them. */
export async function downloadedLines(download: Download): Promise<string[]> {
  const stream = await download.createReadStream();
  const chunks: Buffer[] = [];
  for await (const chunk of stream) chunks.push(Buffer.from(chunk as Uint8Array));
  const text = Buffer.concat(chunks).toString('utf8');
  return text
    .split('\n')
    .filter((line, index, all) => !(/^=+$/.test(line) && (all[index - 1] ?? '').length === line.length))
    .map((line) => line.trim())
    .filter((line) => line !== '');
}

/** The part of an obligation's page the library and the register own, read as text. */
export async function obligationFacts(page: Page, obligationHref: string): Promise<string> {
  await page.goto(obligationHref);
  const panels = page.locator('[data-identity-panel], [data-duty-panel], [data-scope-panel], [data-versions-panel]');
  await expect(panels.first()).toBeVisible();
  await expect(page.locator('[data-loading-state]')).toHaveCount(0);
  return (await panels.allInnerTexts()).join('\n---\n');
}
