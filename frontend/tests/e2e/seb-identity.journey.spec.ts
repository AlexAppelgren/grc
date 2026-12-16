import type { Page } from '@playwright/test';

import { expect, test } from './support/api-guard';
import { answerEntra } from './support/entra';
import { allowFreshContext, allowStepUp, LOGINS, signInAs, signOut, stepUp } from './support/sign-in';

// SEB edition: signing in through Entra ID, the refusal of a person with no
// role here, signing out, and the step-up that a guarded action asks for
// (backend-dotnet/PORTING.md). Tagged @seb: they run only on the SEB stack, the
// .NET API with its E2E seed and a mock OpenID Connect server in Entra ID's
// place (support/entra.ts, playwright.config.ts). Every sign-in goes through
// the app's sign-in screen and the identity provider's page; no token or
// cookie is set by hand.

test.describe('SEB sign-in through Entra ID @seb', () => {
  test('ID-S42 a person who opens a screen without a session signs in and comes back to it', async ({ page, apiGuard }) => {
    allowFreshContext(apiGuard);
    await page.goto('/watch');
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('returnTo') === '/watch');
    await expect(page.getByRole('heading', { level: 1, name: 'Sign in' })).toBeVisible();
    // Each screen names its own browser tab.
    await expect(page).toHaveTitle('Sign in · Compliance Watch');
    await page.getByRole('link', { name: 'Sign in with Entra ID' }).click();
    await answerEntra(page, LOGINS.complianceOfficer);
    await expect(page).toHaveURL((url) => url.pathname === '/watch');
    await expect(page).toHaveTitle('Watch · Compliance Watch');
    await expect(page.locator('[data-who-panel]')).toContainText(LOGINS.complianceOfficer.name);
    await expect(page.getByRole('navigation', { name: 'Main' }).first()).toBeVisible();
  });

  test('ID-S43 a person with no role in the service is told so and gets no session', async ({ page, apiGuard }) => {
    allowFreshContext(apiGuard);
    await page.goto('/sign-in');
    await page.getByRole('link', { name: 'Sign in with Entra ID' }).click();
    await answerEntra(page, LOGINS.noRole);
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('error') === 'no_access');
    await expect(page.locator('[data-sign-in-error]')).toHaveText(
      'You are signed in to Entra ID, but your account has no role in this service. Ask an administrator to give you one.',
    );
    // Still no session: a gated screen sends the person back to sign in.
    await page.goto('/watch');
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('returnTo') === '/watch');
  });

  test('ID-S45 a person an administrator deactivated is refused although Entra ID still gives them a role', async ({ page, apiGuard }) => {
    allowFreshContext(apiGuard);
    await page.goto('/sign-in');
    await page.getByRole('link', { name: 'Sign in with Entra ID' }).click();
    await answerEntra(page, LOGINS.deactivated);
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('error') === 'no_access');
    await page.goto('/watch');
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('returnTo') === '/watch');
  });

  test('ID-S49 signing out ends the session and leaves the person on the sign-in screen', async ({ page, apiGuard }) => {
    allowFreshContext(apiGuard);
    await signInAs(page, LOGINS.reader);
    await signOut(page);
    await expect(page.getByRole('link', { name: 'Sign in with Entra ID' })).toBeVisible();
    await page.goto('/watch');
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('returnTo') === '/watch');
  });

  test('ID-S52 an administrator crosses to the library console and back, and a person with no console page gets no link', async ({ page, browser, apiGuard }) => {
    await signInAs(page, LOGINS.admin);
    const rail = page.getByRole('navigation', { name: 'Main' }).first();
    // An administrator holds agents.manage, which opens Agent identities in the console.
    await rail.getByRole('link', { name: 'Library console' }).click();
    await expect(page).toHaveURL((url) => url.pathname === '/console/agent-identities');
    await expect(page.getByRole('heading', { level: 1, name: 'Agent identities' })).toBeVisible();
    await expect(rail.getByRole('link', { name: 'Library console' })).toHaveCount(0);
    await rail.getByRole('link', { name: 'Back to Today' }).click();
    await expect(page).toHaveURL((url) => url.pathname === '/');
    await expect(rail.getByRole('link', { name: 'Library console' })).toBeVisible();

    // A reader holds nothing a console page answers to.
    const readerContext = await browser.newContext();
    try {
      const reader = await readerContext.newPage();
      apiGuard.watch(reader);
      await signInAs(reader, LOGINS.reader);
      const readerRail = reader.getByRole('navigation', { name: 'Main' }).first();
      await expect(readerRail.getByRole('link', { name: 'Today' })).toBeVisible();
      await expect(readerRail.getByRole('link', { name: 'Library console' })).toHaveCount(0);
    } finally {
      await readerContext.close();
    }
  });

  test('ID-S43 the security log names a refused sign-in and a sign-in that went through, in words', async ({ page, browser, apiGuard }) => {
    // A person with no role tries first, so the refusal is among the newest entries.
    const strangerContext = await browser.newContext();
    try {
      const stranger = await strangerContext.newPage();
      apiGuard.watch(stranger);
      await stranger.goto('/sign-in');
      await stranger.getByRole('link', { name: 'Sign in with Entra ID' }).click();
      await answerEntra(stranger, LOGINS.noRole);
      await expect(stranger).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('error') === 'no_access');
    } finally {
      await strangerContext.close();
    }

    await signInAs(page, LOGINS.admin, '/admin/security-log');
    await expect(page.getByRole('heading', { level: 1, name: 'Security log' })).toBeVisible();
    const log = page.locator('[data-security-log]');
    const refused = log.locator('[data-event="sign_in"][data-success="false"]').filter({ hasText: LOGINS.noRole.email }).first();
    await expect(refused).toContainText('Sign-in refused');
    await expect(refused).toContainText('No role in Compliance Watch');
    await expect(refused).toContainText('Entra ID');
    const signedIn = log.locator('[data-event="sign_in"][data-success="true"]').filter({ hasText: LOGINS.admin.email }).first();
    await expect(signedIn).toContainText('Signed in');
    await expect(signedIn).toContainText('Entra ID');
  });

  test('ID-S46 a guarded action asks the person to sign in again in a window, then finishes', async ({ page, apiGuard }) => {
    await signInAs(page, LOGINS.complianceOfficer, '/me/calendar-feeds');
    // A new calendar feed hands out an address that reads the bank's open work: it needs a fresh sign-in.
    allowStepUp(apiGuard, /\/api\/v1\/calendar-feeds$/);
    const created = page.waitForResponse((r) => r.url().endsWith('/api/v1/calendar-feeds') && r.request().method() === 'POST' && r.status() === 201);
    await page.getByRole('button', { name: 'New feed' }).click();
    // The person signs in again in the window the prompt opens; it reports back to this page and
    // closes itself, and the page retries the action once.
    await stepUp(page, LOGINS.complianceOfficer);
    const feedId = ((await (await created).json()) as { feed: { id: string } }).feed.id;
    try {
      const address = page.getByRole('dialog', { name: 'Copy this address into your calendar' });
      await expect(address).toBeVisible();
      await address.getByRole('button', { name: 'Done' }).click();
      await expect(page.locator(`[data-feed-id="${feedId}"]`)).toBeVisible();
    } finally {
      // Leave the seed as it was, on failure too: the feed is revoked through the API the screen uses.
      const revoked = await page.request.delete(`/api/v1/calendar-feeds/${feedId}`);
      expect(revoked.ok()).toBe(true);
    }
  });

  test('ID-S46 a step-up that Entra ID does not confirm says it failed, and nothing is changed', async ({ page, apiGuard }) => {
    await signInAs(page, LOGINS.complianceOfficer, '/me/calendar-feeds');
    allowStepUp(apiGuard, /\/api\/v1\/calendar-feeds$/);
    let created = 0;
    page.on('response', (r) => {
      if (r.url().endsWith('/api/v1/calendar-feeds') && r.request().method() === 'POST' && r.status() === 201) created += 1;
    });
    await page.getByRole('button', { name: 'New feed' }).click();
    const prompt = page.getByRole('dialog', { name: 'Confirm it is you' });
    await expect(prompt).toBeVisible();
    const opened = page.waitForEvent('popup');
    await prompt.getByRole('button', { name: 'Sign in with Entra ID' }).click();
    const popup = await opened;
    const closed = popup.waitForEvent('close');
    // Entra ID signs the person in, but not under the authentication context a step-up needs.
    await answerEntra(popup, LOGINS.complianceOfficer);
    // The window lands on /step-up-done?error=step_up_failed, tells this page and closes.
    await closed;
    await expect(prompt.getByRole('alert')).toHaveText('The confirmation did not go through. Try again or cancel.');
    await prompt.getByRole('button', { name: 'Cancel' }).click();
    await expect(prompt).toBeHidden();
    await expect(page.getByRole('dialog', { name: 'Copy this address into your calendar' })).toHaveCount(0);
    expect(created).toBe(0);

    // The same landing page in a window nothing opened stays open, and reads as a failure.
    await page.goto('/step-up-done?error=step_up_failed');
    await expect(page.getByRole('heading', { level: 1, name: 'The confirmation did not go through' })).toBeVisible();
    await expect(page.getByText('Confirmation received')).toHaveCount(0);
  });
});

// A session that ends while a person is writing (SPEC 4.1): the page stays, the prompt asks
// them to sign in again in a window, and what they typed is still there. The session is ended
// the way a person ends one, from My sessions on another device of theirs. Elin Strand is the
// roster's person for these two journeys alone, so ending every other session of hers ends
// nobody else's; they run one after the other for the same reason.
test.describe('a session that ends while a person is writing @seb', () => {
  test.describe.configure({ mode: 'serial' });

  const WRITER = LOGINS.sessionWriter;
  const DELEGATE = LOGINS.ownerApprover.name;
  const ENDED = 'the session was ended from another device, so the write finds none';
  // A week from the organisation's today (Europe/Stockholm), never a literal date.
  const bankToday = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Stockholm' }).format(new Date());
  const lastDay = new Date(`${bankToday}T12:00:00Z`);
  lastDay.setUTCDate(lastDay.getUTCDate() + 7);
  const untilDate = lastDay.toISOString().slice(0, 10);

  /** Her other device: signed in, on My sessions, where she signs out every device but this one. */
  async function signOutHerOtherDevices(device: Page): Promise<void> {
    await device.goto('/me/sessions');
    await expect(device.getByRole('heading', { level: 1, name: 'My sessions' })).toBeVisible();
    const others = device.locator('[data-session-id]:not([data-current])');
    await expect(others.first()).toBeVisible();
    while ((await others.count()) > 0) {
      const before = await others.count();
      await others.first().getByRole('button', { name: 'Sign out this device' }).click();
      await expect(others).toHaveCount(before - 1);
    }
  }

  /** Ends an absence a failed earlier run may have left, and settles on the empty form. */
  async function backAtWork(target: Page): Promise<void> {
    await target.goto('/me/out-of-office');
    const endNow = target.getByRole('button', { name: 'End now' });
    const setButton = target.getByRole('button', { name: 'Set out of office' });
    await expect(endNow.or(setButton).first()).toBeVisible();
    if (await endNow.isVisible()) await endNow.click();
    await expect(setButton).toBeVisible();
  }

  /** Types the absence into the form: the last day and the delegate, picked from the list. */
  async function typeAbsence(page: Page): Promise<void> {
    await page.goto('/me/out-of-office');
    await expect(page.getByRole('heading', { level: 1, name: 'Out of office' })).toBeVisible();
    await page.getByLabel('Away until').fill(untilDate);
    const combo = page.getByRole('combobox', { name: 'Delegate' });
    await combo.fill(DELEGATE.slice(0, 4));
    await page.getByRole('listbox', { name: 'People' }).getByRole('option', { name: DELEGATE, exact: true }).click();
    await expect(combo).toHaveValue(DELEGATE);
  }

  /** Saves, finds the session ended, and opens the sign-in window from the prompt. */
  async function saveIntoEndedSession(page: Page): Promise<Page> {
    await page.getByRole('button', { name: 'Set out of office' }).click();
    const prompt = page.getByRole('dialog', { name: 'Your session has ended' });
    await expect(prompt).toBeVisible();
    await expect(prompt).toContainText('What you just sent was not saved.');
    await expect(page).toHaveURL((url) => url.pathname === '/me/out-of-office');
    const opened = page.waitForEvent('popup');
    await prompt.getByRole('button', { name: 'Sign in with Entra ID' }).click();
    return opened;
  }

  test('ID-S53 the same person signs in again in a window and saves what they had typed', async ({ page, browser, apiGuard }) => {
    apiGuard.allow(/\/api\/v1\/me\/out-of-office$/, 401, ENDED);
    const deviceContext = await browser.newContext();
    const device = await deviceContext.newPage();
    apiGuard.watch(device);
    try {
      await signInAs(device, WRITER);
      await signInAs(page, WRITER, '/me/out-of-office');
      await backAtWork(page);
      await typeAbsence(page);

      await signOutHerOtherDevices(device);
      const popup = await saveIntoEndedSession(page);
      const closed = popup.waitForEvent('close');
      await answerEntra(popup, WRITER);
      await closed;
      await expect(page.getByRole('dialog', { name: 'Your session has ended' })).toBeHidden();

      // The page kept what she typed, and the second save goes through on the new session.
      await expect(page.getByLabel('Away until')).toHaveValue(untilDate);
      await expect(page.getByRole('combobox', { name: 'Delegate' })).toHaveValue(DELEGATE);
      await page.getByRole('button', { name: 'Set out of office' }).click();
      await expect(page.locator('[data-away]').getByRole('heading', { name: 'You are away' })).toBeVisible();
      await expect(page.locator('[data-who-panel]')).toContainText(WRITER.name);
    } finally {
      // Leave her at work, on failure too, from the device whose session never ended.
      try {
        await backAtWork(device);
      } finally {
        await deviceContext.close();
      }
    }
  });

  test('ID-S53 another person who signs in in that window gets a page loaded afresh, never the first person’s', async ({ page, browser, apiGuard }) => {
    apiGuard.allow(/\/api\/v1\/me\/out-of-office$/, 401, ENDED);
    const deviceContext = await browser.newContext();
    const device = await deviceContext.newPage();
    apiGuard.watch(device);
    try {
      await signInAs(device, WRITER);
      await signInAs(page, WRITER, '/me/out-of-office');
      await backAtWork(page);
      await typeAbsence(page);

      await signOutHerOtherDevices(device);
      const popup = await saveIntoEndedSession(page);
      const closed = popup.waitForEvent('close');
      const reloaded = page.waitForEvent('load');
      await answerEntra(popup, LOGINS.reader);
      await closed;
      await reloaded;

      // The page is loaded afresh for the person who signed in: her typing is gone with her.
      await expect(page.getByRole('dialog', { name: 'Your session has ended' })).toHaveCount(0);
      await expect(page.locator('[data-who-panel]')).toContainText(LOGINS.reader.name);
      await expect(page.locator('[data-who-panel]')).not.toContainText(WRITER.name);
      await expect(page.getByLabel('Away until')).toHaveValue('');
      await expect(page.getByRole('combobox', { name: 'Delegate' })).toHaveValue('');
    } finally {
      await deviceContext.close();
    }
  });
});
