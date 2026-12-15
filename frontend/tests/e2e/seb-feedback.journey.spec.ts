import { expect, test } from './support/api-guard';
import { allowNoSession, chooseFromAccountMenu, SEB_PEOPLE, signInWithEntra } from './support/entra';

// SEB edition: the feedback button. A person sends feedback from the account
// menu, sees it under My feedback, an administrator answers and closes it on
// the triage screen, and the sender reads the answer. Tagged @seb: it runs only
// on the SEB stack (support/entra.ts, playwright.config.ts).
//
// Feedback is never deleted, so the journey leaves no seeded row changed: it
// files a new item with a title of its own and works only on that one.

test.describe('SEB feedback @seb', () => {
  test('FBK-S1, FBK-S2, FBK-S3 a person sends feedback, an administrator answers it, and the sender reads the answer', async ({ page, browser, apiGuard }) => {
    allowNoSession(apiGuard);
    const title = `The briefing date reads in the wrong order ${Date.now()}`;
    const answer = 'Thank you. Dates now follow your language setting.';

    // The sender.
    await signInWithEntra(page, SEB_PEOPLE.officer, '/watch');
    await chooseFromAccountMenu(page, 'Send feedback');
    const dialog = page.getByRole('dialog', { name: 'Send feedback' });
    await dialog.getByLabel('What is it about').selectOption({ label: 'Something looks wrong' });
    await dialog.getByLabel('Title').fill(title);
    await dialog.getByLabel('Description').fill('On the watch feed the dates show month before day.');
    const sent = page.waitForResponse((r) => r.url().endsWith('/api/v1/feedback') && r.request().method() === 'POST' && r.status() === 201);
    await dialog.getByRole('button', { name: 'Send', exact: true }).click();
    const { id, pagePath } = (await (await sent).json()) as { id: string; pagePath: string };
    // Only the path of the page is sent, never its query or what is on it.
    expect(pagePath).toBe('/watch');
    const thanks = page.getByRole('dialog', { name: 'Thank you' });
    await expect(thanks).toBeVisible();
    await thanks.getByRole('link', { name: 'Open My feedback' }).click();
    await expect(page).toHaveURL((url) => url.pathname === '/me/feedback');
    const mine = page.locator(`[data-feedback-id="${id}"]`);
    await expect(mine).toContainText(title);
    await expect(mine).toHaveAttribute('data-feedback-kind', 'open');
    await expect(mine.getByText('New', { exact: true })).toBeVisible();

    // The administrator, in a browser of their own.
    const adminContext = await browser.newContext();
    try {
      const admin = await adminContext.newPage();
      apiGuard.watch(admin);
      await signInWithEntra(admin, SEB_PEOPLE.admin, '/admin/feedback');
      await expect(admin.getByRole('heading', { level: 1, name: 'Feedback' })).toBeVisible();
      const row = admin.locator(`[data-feedback-id="${id}"]`);
      await expect(row).toContainText(title);
      await expect(row).toContainText(SEB_PEOPLE.officer.name);
      await row.getByRole('button', { name: 'Decide' }).click();
      const decide = admin.getByRole('dialog', { name: /^Decide on feedback \d+$/ });
      await decide.getByLabel('Status').selectOption({ label: 'Done' });
      await decide.getByLabel('Answer to the sender').fill(answer);
      const saved = admin.waitForResponse((r) => r.url().endsWith(`/api/v1/feedback/${id}`) && r.request().method() === 'PATCH' && r.status() === 200);
      await decide.getByRole('button', { name: 'Save' }).click();
      await saved;
      await expect(decide).toBeHidden();
      // The list shows open feedback by default: the closed item leaves it.
      await expect(row).toHaveCount(0);
      await admin.getByLabel('Open or closed').selectOption({ label: 'Open and closed' });
      await expect(row).toHaveAttribute('data-feedback-status', 'done');
    } finally {
      await adminContext.close();
    }

    // The sender reads the answer.
    await page.reload();
    await expect(mine).toHaveAttribute('data-feedback-kind', 'closed');
    await expect(mine.getByText('Done', { exact: true })).toBeVisible();
    await expect(mine.locator('[data-feedback-response]')).toContainText(answer);
    await expect(mine.locator('[data-feedback-response]')).toContainText(SEB_PEOPLE.admin.name);
  });
});
