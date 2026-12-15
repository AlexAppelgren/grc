import { expect, test } from './support/api-guard';
import { allowNoSession, answerEntra, SEB_PEOPLE, signInWithEntra, signOutOfEntra } from './support/entra';

// SEB edition: signing in through Entra ID, the refusal of a person with no
// role here, signing out, and the step-up that a guarded action asks for
// (backend-dotnet/PORTING.md). Tagged @seb: they run only on the SEB stack, the
// .NET API with its E2E seed and a mock OpenID Connect server in Entra ID's
// place (support/entra.ts, playwright.config.ts). Every sign-in goes through
// the app's sign-in screen and the identity provider's page; no token or
// cookie is set by hand.

test.describe('SEB sign-in through Entra ID @seb', () => {
  test('SEB-S1 a person who opens a screen without a session signs in and comes back to it', async ({ page, apiGuard }) => {
    allowNoSession(apiGuard);
    await page.goto('/watch');
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('returnTo') === '/watch');
    await expect(page.getByRole('heading', { level: 1, name: 'Sign in' })).toBeVisible();
    // Each screen names its own browser tab.
    await expect(page).toHaveTitle('Sign in · Compliance Watch');
    await page.getByRole('link', { name: 'Sign in with Entra ID' }).click();
    await answerEntra(page, SEB_PEOPLE.officer);
    await expect(page).toHaveURL((url) => url.pathname === '/watch');
    await expect(page).toHaveTitle('Watch · Compliance Watch');
    await expect(page.locator('[data-who-panel]')).toContainText(SEB_PEOPLE.officer.name);
    await expect(page.getByRole('navigation', { name: 'Main' }).first()).toBeVisible();
  });

  test('SEB-S2 a person with no role in the service is told so and gets no session', async ({ page, apiGuard }) => {
    allowNoSession(apiGuard);
    await page.goto('/sign-in');
    await page.getByRole('link', { name: 'Sign in with Entra ID' }).click();
    await answerEntra(page, SEB_PEOPLE.noRole);
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('error') === 'no_access');
    await expect(page.locator('[data-sign-in-error]')).toHaveText(
      'You are signed in to Entra ID, but your account has no role in this service. Ask an administrator to give you one.',
    );
    // Still no session: a gated screen sends the person back to sign in.
    await page.goto('/watch');
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('returnTo') === '/watch');
  });

  test('SEB-S6 a person an administrator deactivated is refused although Entra ID still gives them a role', async ({ page, apiGuard }) => {
    allowNoSession(apiGuard);
    await page.goto('/sign-in');
    await page.getByRole('link', { name: 'Sign in with Entra ID' }).click();
    await answerEntra(page, SEB_PEOPLE.deactivated);
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('error') === 'no_access');
    await page.goto('/watch');
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('returnTo') === '/watch');
  });

  test('SEB-S3 signing out ends the session and leaves the person on the sign-in screen', async ({ page, apiGuard }) => {
    allowNoSession(apiGuard);
    await signInWithEntra(page, SEB_PEOPLE.reader);
    await signOutOfEntra(page);
    await expect(page.getByRole('link', { name: 'Sign in with Entra ID' })).toBeVisible();
    await page.goto('/watch');
    await expect(page).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('returnTo') === '/watch');
  });

  test('SEB-S8 an administrator crosses to the library console and back, and a person with no console page gets no link', async ({ page, browser, apiGuard }) => {
    allowNoSession(apiGuard);
    await signInWithEntra(page, SEB_PEOPLE.admin);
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
      await signInWithEntra(reader, SEB_PEOPLE.reader);
      const readerRail = reader.getByRole('navigation', { name: 'Main' }).first();
      await expect(readerRail.getByRole('link', { name: 'Today' })).toBeVisible();
      await expect(readerRail.getByRole('link', { name: 'Library console' })).toHaveCount(0);
    } finally {
      await readerContext.close();
    }
  });

  test('SEB-S10 the security log names a refused sign-in and a sign-in that went through, in words', async ({ page, browser, apiGuard }) => {
    allowNoSession(apiGuard);
    // A person with no role tries first, so the refusal is among the newest entries.
    const strangerContext = await browser.newContext();
    try {
      const stranger = await strangerContext.newPage();
      apiGuard.watch(stranger);
      await stranger.goto('/sign-in');
      await stranger.getByRole('link', { name: 'Sign in with Entra ID' }).click();
      await answerEntra(stranger, SEB_PEOPLE.noRole);
      await expect(stranger).toHaveURL((url) => url.pathname === '/sign-in' && url.searchParams.get('error') === 'no_access');
    } finally {
      await strangerContext.close();
    }

    await signInWithEntra(page, SEB_PEOPLE.admin, '/admin/security-log');
    await expect(page.getByRole('heading', { level: 1, name: 'Security log' })).toBeVisible();
    const log = page.locator('[data-security-log]');
    const refused = log.locator('[data-event="sign_in"][data-success="false"]').filter({ hasText: SEB_PEOPLE.noRole.email }).first();
    await expect(refused).toContainText('Sign-in refused');
    await expect(refused).toContainText('No role in Compliance Watch');
    await expect(refused).toContainText('Entra ID');
    const signedIn = log.locator('[data-event="sign_in"][data-success="true"]').filter({ hasText: SEB_PEOPLE.admin.email }).first();
    await expect(signedIn).toContainText('Signed in');
    await expect(signedIn).toContainText('Entra ID');
  });

  test('SEB-S4 a guarded action asks the person to sign in again in a window, then finishes', async ({ page, apiGuard }) => {
    allowNoSession(apiGuard);
    await signInWithEntra(page, SEB_PEOPLE.officer, '/me/calendar-feeds');
    // A new calendar feed hands out an address that reads the bank's open work: it needs a fresh sign-in.
    apiGuard.allow(/\/api\/v1\/calendar-feeds$/, 403, 'the sign-in is not recent, so the API asks for a step-up');
    const created = page.waitForResponse((r) => r.url().endsWith('/api/v1/calendar-feeds') && r.request().method() === 'POST' && r.status() === 201);
    await page.getByRole('button', { name: 'New feed' }).click();
    const prompt = page.getByRole('dialog', { name: 'Confirm it is you' });
    await expect(prompt).toBeVisible();
    const opened = page.waitForEvent('popup');
    await prompt.getByRole('button', { name: 'Sign in with Entra ID' }).click();
    const popup = await opened;
    apiGuard.watch(popup);
    const closed = popup.waitForEvent('close');
    await answerEntra(popup, SEB_PEOPLE.officer, true);
    // The window reports back to this page and closes itself; the page retries the action once.
    await closed;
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

  test('SEB-S9 a step-up that Entra ID does not confirm says it failed, and nothing is changed', async ({ page, apiGuard }) => {
    allowNoSession(apiGuard);
    await signInWithEntra(page, SEB_PEOPLE.officer, '/me/calendar-feeds');
    apiGuard.allow(/\/api\/v1\/calendar-feeds$/, 403, 'the sign-in is not recent, so the API asks for a step-up');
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
    apiGuard.watch(popup);
    const closed = popup.waitForEvent('close');
    // Entra ID signs the person in, but not under the authentication context a step-up needs.
    await answerEntra(popup, SEB_PEOPLE.officer);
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
