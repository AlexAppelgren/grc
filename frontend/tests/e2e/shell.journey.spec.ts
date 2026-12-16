import { expect, test } from './support/api-guard';
import { allowFreshContext, LOGINS, signInAs } from './support/sign-in';

// The shell smoke (@smoke): the app boots under `next start`, a person signs in
// with Entra ID, the wordmark has its accessible name, and Today renders. Every
// screen sits behind the session gate, so this spec needs the real backend.
//
// It asserts the shell, never Today's contents: what Today shows belongs to
// HOM-S1 in home.journey.spec.ts, which names the seeded records it reads.

test.describe('app shell @seb', () => {
  test('loads Today with the wordmark and the navigation @smoke', async ({ page }) => {
    await signInAs(page, LOGINS.reader);
    await expect(page).toHaveURL(/\/$/);
    await expect(page.getByRole('img', { name: 'Compliance Watch' }).first()).toBeVisible();
    await expect(page.getByRole('heading', { level: 1, name: 'What is coming, and where we stand' })).toBeVisible();
    await expect(page.locator('#main')).toBeVisible();
    await expect(page.getByRole('navigation', { name: 'Main' }).first()).toBeVisible();
  });

  // A session that ended by itself (idle, revoked, past its limit) looks the
  // same to the gate as none at all, so this covers a timed-out session too.
  test('a visitor with no session on a gated address lands on the sign-in screen', async ({ page, apiGuard }) => {
    allowFreshContext(apiGuard);
    await page.goto('/watch');
    await expect(page).toHaveURL(/\/sign-in\?returnTo=%2Fwatch$/);
    await expect(page.getByRole('heading', { level: 1, name: 'Sign in' })).toBeVisible();
    await expect(page.getByRole('navigation', { name: 'Main' })).toHaveCount(0);
  });

  test('NFR-S21 a page runs only the scripts the server marked for it, and moving between screens breaks no rule', async ({ page }) => {
    const violations: string[] = [];
    page.on('console', (message) => {
      if (/Content Security Policy/i.test(message.text())) violations.push(message.text());
    });
    await signInAs(page, LOGINS.reader);

    // Every page answer carries its own nonce, and inline script runs only with it.
    const scriptSources: string[] = [];
    for (const path of ['/', '/watch']) {
      const response = await page.goto(path);
      const policy = response?.headers()['content-security-policy'] ?? '';
      const scriptSrc = policy.split(';').map((d) => d.trim()).find((d) => d.startsWith('script-src ')) ?? '';
      expect(scriptSrc).toMatch(/'nonce-[A-Za-z0-9+/=_-]+'/);
      expect(scriptSrc).not.toContain("'unsafe-inline'");
      scriptSources.push(scriptSrc);
    }
    expect(scriptSources[0]).not.toEqual(scriptSources[1]);

    // A signed-in move from one screen to another, through the navigation.
    await expect(page).toHaveTitle('Watch · Compliance Watch');
    await page.getByRole('navigation', { name: 'Main' }).first().getByRole('link', { name: 'Today' }).click();
    await expect(page).toHaveURL(/\/$/);
    await expect(page.getByRole('heading', { level: 1, name: 'What is coming, and where we stand' })).toBeVisible();
    expect(violations).toEqual([]);
  });
});
