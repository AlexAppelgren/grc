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
});
