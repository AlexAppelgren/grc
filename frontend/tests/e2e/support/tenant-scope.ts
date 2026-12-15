import { mkdirSync, rmSync, statSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';

import type { Browser, Page, TestInfo } from '@playwright/test';

import { type ApiGuard, expect, test } from './api-guard';
import { allowStepUp, LOGINS, signInAs, stepUpIfAsked } from './sign-in';

// The organisation's regulatory scope is one record every worker shares. The journeys that
// change it (FP-S2, FP-S5 and FP-S16's requests, WAT-S10's and REG-S15's standard, J-10's
// request) and the ones that read what it hides or reveals (FP-S13's watched-market view, INV-S11's
// outside view of the standard) take turns through this lock, one directory per E2E stack:
// `mkdir` either creates it or fails, so exactly one journey holds it. A describe block takes
// it with `test.beforeEach(lockTenantAScope)` and gives it back with
// `test.afterEach(unlockTenantAScope)`, which runs on failure too. The time spent waiting is
// added to the journey's own timeout; a lock older than the longest journey is taken over,
// so a run that was killed mid-journey never blocks the next one.

const LOCK = path.join(os.tmpdir(), `cw-e2e-tenant-a-scope-${process.env.E2E_DATABASE_NAME ?? 'default'}`);
const STALE_MS = 4 * 60_000;
const POLL_MS = 250;
/** Whether this worker holds the lock, so a journey that timed out waiting never frees another's. */
let held = false;

function taken(): boolean {
  try {
    mkdirSync(LOCK);
    return true;
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code !== 'EEXIST') throw error;
    return false;
  }
}

function stale(): boolean {
  try {
    return Date.now() - statSync(LOCK).mtimeMs > STALE_MS;
  } catch (error) {
    // Released between the failed mkdir and this look: try again.
    if ((error as NodeJS.ErrnoException).code === 'ENOENT') return false;
    throw error;
  }
}

export async function lockTenantAScope(): Promise<void> {
  const own = test.info().timeout;
  const started = Date.now();
  // No deadline while waiting; the journey's own starts again once it holds the lock.
  test.info().setTimeout(0);
  while (!taken()) {
    if (stale()) rmSync(LOCK, { recursive: true, force: true });
    await new Promise((resolve) => setTimeout(resolve, POLL_MS));
  }
  held = true;
  test.info().setTimeout(own + (Date.now() - started));
}

export function unlockTenantAScope(): void {
  if (!held) return;
  held = false;
  rmSync(LOCK, { recursive: true, force: true });
}

// ---------------------------------------------------------------------------
// Following a standard, the way people do: the compliance officer asks to add ISO/IEC 27001
// to the regulatory scope and the approver approves with a fresh Entra ID step-up (four
// eyes). There is no back door that switches the scope; a journey that needs the standard
// followed takes the lock above, calls follow(), and always calls restore().
// ---------------------------------------------------------------------------

const STANDARD = { dimension: 'standard', term: 'iso_iec_27001', label: /^ISO\/IEC 27001$/, name: 'ISO/IEC 27001' };

export interface StandardScope {
  /** Adds the standard to the scope: requested by the officer, approved by the approver. */
  follow(): Promise<void>;
  /** Puts the scope back as seeded, following no standard, and closes the approver's window. Safe after a failure. */
  restore(): Promise<void>;
}

function standardGroup(page: Page) {
  return page.locator(`[data-dimension="${STANDARD.dimension}"]`);
}

/** The scope page, with a request of the officer's own still waiting withdrawn first. */
async function openScopeClean(officer: Page): Promise<void> {
  await officer.goto('/admin/footprint');
  const mine = officer.locator('[data-pending-request]').filter({ hasText: /You requested this on/ });
  await expect(mine.or(officer.locator('[data-footprint-dimensions]')).first()).toBeVisible();
  if ((await mine.count()) > 0) {
    await mine.getByRole('button', { name: 'Withdraw' }).click();
    await expect(officer.locator('[data-pending-request]')).toHaveCount(0);
  }
}

async function requestStandard(officer: Page, follow: boolean): Promise<void> {
  await officer.getByRole('button', { name: 'Propose a change' }).click();
  const box = standardGroup(officer).getByRole('checkbox', { name: STANDARD.label });
  if (follow) await box.check();
  else await box.uncheck();
  const draft = officer.locator('[data-draft-preview]');
  await expect(draft.getByRole('heading', { name: `Your change: ${follow ? 'Add' : 'Remove'} ${STANDARD.name}` })).toBeVisible();
  await expect(draft.getByText('Loading…')).toHaveCount(0);
  await draft.getByRole('button', { name: 'Request approval' }).click();
  await expect(officer.getByText('Sent for approval.', { exact: true })).toBeVisible();
}

async function approveRequest(approver: Page): Promise<void> {
  await approver.goto('/admin/footprint');
  await approver.locator('[data-pending-request]').getByRole('button', { name: 'Approve' }).click();
  await approver.getByRole('dialog', { name: /^Approve ".+"\?$/ }).getByRole('button', { name: 'Approve and confirm' }).click();
  await stepUpIfAsked(approver, LOGINS.approver, approver.getByText('Approved. The regulatory scope has changed.'));
  await expect(approver.locator('[data-pending-request]')).toHaveCount(0);
}

/** `officer` is signed in as LOGINS.complianceOfficer. Opens the approver's own window, held to the same guard. */
export async function followStandard(officer: Page, browser: Browser, apiGuard: ApiGuard, testInfo: TestInfo): Promise<StandardScope> {
  allowStepUp(apiGuard, /\/footprint\/requests\/[^/]+\/approve$/);
  const context = await browser.newContext({ baseURL: testInfo.project.use.baseURL });
  const approver = await context.newPage();
  apiGuard.watch(approver);
  await signInAs(approver, LOGINS.approver);
  return {
    async follow() {
      await openScopeClean(officer);
      await requestStandard(officer, true);
      await approveRequest(approver);
    },
    async restore() {
      try {
        await openScopeClean(officer);
        if ((await standardGroup(officer).locator(`[data-term="${STANDARD.term}"]`).count()) > 0) {
          await requestStandard(officer, false);
          await approveRequest(approver);
        }
      } finally {
        await context.close();
      }
    },
  };
}
