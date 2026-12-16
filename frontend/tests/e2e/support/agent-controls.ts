import { mkdirSync, rmSync, statSync } from 'node:fs';
import os from 'node:os';
import path from 'node:path';

import type { Locator, Page } from '@playwright/test';

import { type ApiGuard, expect, test } from './api-guard';
import { type Person, stepUpIfAsked } from './sign-in';

// The organisation's controls over its own agent on /admin/agents (AGT-S5, AGT-S6, AGT-S7),
// driven through the screen the way an administrator drives them, and the teardown that puts
// the seeded agent and cap back (backend-dotnet, Seed/E2ESeed.Agents.cs) whatever state a
// failed journey left them in.

/** The organisation's own agent and its seeded state. */
export const SEEDED_AGENT = 'scope-researcher';
export const SEEDED_CAP = '7.00';
// The most runs the journeys leave open on the agent at once: run now and two requests.
const SEEDED_RUNS_AT_MOST = 5;
/** The markets the screen offers: the organisation operates in Sweden and watches none. */
const OFFERED_MARKETS = ['Sweden'] as const;
/** As seeded the agent names no market, so it covers every market the organisation follows. */
export const SEEDED_MARKETS: readonly string[] = [];

/**
 * The stand-in runner starts nothing, so the worker closes an open run as failed on its next
 * pass, at most half a minute after it opened. A stop that arrives after that is told the run
 * had already finished, which the screen says in words.
 */
export function allowStopAfterTheRunEnded(apiGuard: ApiGuard): void {
  apiGuard.allow(/\/api\/v1\/agent-runs\/[^/]+\/interrupt$/, 409, 'the worker closed the run before the stop arrived (run_finished)');
}

export function agentCard(page: Page): Locator {
  return page.locator(`[data-agent-key="${SEEDED_AGENT}"]`);
}

/** Open the agents screen and settle on the seeded agent's card. */
export async function openAgents(page: Page): Promise<Locator> {
  await page.goto('/admin/agents');
  const card = agentCard(page);
  await expect(card).toBeVisible();
  return card;
}

/** "Set cap" with `amount` euro, settled on the confirmation. */
export async function setCap(page: Page, amount: string): Promise<void> {
  const form = page.locator('[data-cap-form]');
  await form.getByLabel('Monthly cap in euro').fill(amount);
  await form.getByRole('button', { name: 'Set cap' }).click();
  await expect(form.getByText('Cap set.')).toBeVisible();
}

/** "Change when and what": pick a cadence and exactly the markets named, then save. */
export async function changeSchedule(card: Locator, cadence: string, markets: readonly string[]): Promise<void> {
  await card.getByRole('button', { name: 'Change when and what' }).click();
  const form = card.locator('[data-schedule-form]');
  await form.getByLabel('Runs').selectOption({ label: cadence });
  for (const market of OFFERED_MARKETS) {
    await form.getByRole('checkbox', { name: new RegExp(`^${market}`) }).setChecked(markets.includes(market));
  }
  await form.getByRole('button', { name: 'Save' }).click();
}

/**
 * "Stop run", confirmed. True when the run was stopped, false when the worker had closed it
 * first and the screen said so (see allowStopAfterTheRunEnded).
 */
export async function stopRun(card: Locator): Promise<boolean> {
  await card.getByRole('button', { name: 'Stop run' }).click();
  await card.getByRole('button', { name: 'Stop the run' }).click();
  const stopped = card.getByText('Stopped. The run shows as stopped under Recent runs.');
  const finished = card.getByText('The run had already finished, so there was nothing to stop.');
  await expect(stopped.or(finished).first()).toBeVisible();
  return stopped.isVisible();
}

/**
 * Put the organisation's agent and cap back as seeded: no run left open, on, not paused,
 * weekly over every market, and the seeded cap. Safe to call from any state. Every open run
 * is stopped, one at a time: each research request opens a run of its own, which holds its
 * budget against the cap until it ends.
 */
export async function restoreSeededAgent(page: Page): Promise<void> {
  const card = await openAgents(page);
  await expect(card.locator('[data-run-id]').first()).toBeVisible();
  const stop = card.getByRole('button', { name: 'Stop run' });
  for (let left = SEEDED_RUNS_AT_MOST; left > 0 && (await stop.isVisible()); left -= 1) {
    await stopRun(card);
    await page.reload();
    await expect(card.locator('[data-run-id]').first()).toBeVisible();
  }
  await expect(card.locator('[data-run-state="running"]')).toHaveCount(0);
  const switchOn = card.getByRole('button', { name: 'Switch on' });
  if (await switchOn.isVisible()) {
    await switchOn.click();
    await expect(card.getByText('Switched on.')).toBeVisible();
  }
  const resume = card.getByRole('button', { name: 'Resume' });
  if (await resume.isVisible()) {
    await resume.click();
    await expect(card.getByText('Resumed.')).toBeVisible();
  }
  await changeSchedule(card, 'Weekly', SEEDED_MARKETS);
  await expect(card.getByText('Saved.')).toBeVisible();
  await setCap(page, SEEDED_CAP);
}

/**
 * The organisation's AI switch on /admin/organisation, as `person`, the administrator signed
 * in on `page`, with a fresh Entra ID sign-in when the API asks for one. The journey declares
 * that first 403 with allowStepUp().
 */
export async function setOrganisationAi(page: Page, person: Person, enabled: boolean): Promise<void> {
  await page.goto('/admin/organisation');
  const panel = page.locator('section').filter({ has: page.getByRole('heading', { name: 'Ask and AI drafts' }) });
  const target = panel.getByRole('button', { name: enabled ? 'Switch on' : 'Switch off' });
  const flipped = panel.getByRole('button', { name: enabled ? 'Switch off' : 'Switch on' });
  await expect(target.or(flipped).first()).toBeVisible();
  if (await flipped.isVisible()) return;
  await target.click();
  await stepUpIfAsked(page, person, flipped);
}

// The AI switch is the whole organisation's, and every worker shares the one organisation.
// The journey that switches it off (AGT-S6) and the journeys of this area that need a model's
// answer (ACC-S13's summary) take turns through this lock, one directory per E2E stack, as
// support/tenant-scope.ts does for the regulatory scope: `mkdir` either creates it or fails,
// so exactly one journey holds it. The time spent waiting is added to the journey's own
// timeout; a lock older than the longest journey is taken over, so a run that was killed
// mid-journey never blocks the next one.

const AI_LOCK = path.join(os.tmpdir(), `cw-e2e-ai-switch-${process.env.E2E_DATABASE_NAME ?? 'default'}`);
const STALE_MS = 4 * 60_000;
const POLL_MS = 250;
/** Whether this worker holds the lock, so a journey that timed out waiting never frees another's. */
let held = false;

function taken(): boolean {
  try {
    mkdirSync(AI_LOCK);
    return true;
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code !== 'EEXIST') throw error;
    return false;
  }
}

function stale(): boolean {
  try {
    return Date.now() - statSync(AI_LOCK).mtimeMs > STALE_MS;
  } catch (error) {
    // Released between the failed mkdir and this look: try again.
    if ((error as NodeJS.ErrnoException).code === 'ENOENT') return false;
    throw error;
  }
}

export async function lockAiSwitch(): Promise<void> {
  const own = test.info().timeout;
  const started = Date.now();
  // No deadline while waiting; the journey's own starts again once it holds the lock.
  test.info().setTimeout(0);
  while (!taken()) {
    if (stale()) rmSync(AI_LOCK, { recursive: true, force: true });
    await new Promise((resolve) => setTimeout(resolve, POLL_MS));
  }
  held = true;
  test.info().setTimeout(own + (Date.now() - started));
}

export function unlockAiSwitch(): void {
  if (!held) return;
  held = false;
  rmSync(AI_LOCK, { recursive: true, force: true });
}
