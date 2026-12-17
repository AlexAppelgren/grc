import type { Page } from '@playwright/test';

import { expect, test } from './support/api-guard';
import { seededDateText as dayText, seededIsoDay as isoDay } from './support/dates';
import { LOGINS, signInAs } from './support/sign-in';

// search: the @e2e scenarios from backend/apps/search/app.md, on the SEB edition's stack.
//
// The stack's stand-in embedder (MockEmbedder in backend-dotnet) turns a text into a vector of
// its words and knows no synonyms, so a "concept" here is a query that shares most of its
// words with one record and holds one word no record has: the keyword leg, which needs every
// word, finds nothing, and the vector leg finds the record. The scenario's own phrase,
// "nudging in onboarding", shares no word with the library and finds nothing on this stack.
const IDENTIFIER_QUERY = 'FFFS 2017:2';
const CONCEPT_QUERY = 'Make appropriateness warnings prominent and do not nudge clients to ignore them';
const CONCEPT_HIT = 'Make appropriateness warnings prominent';

// Ask: the answered question shares most of its words with the research payment duty, which
// the lead change (adopted, in force twenty days after the organisation's today) is confirmed
// to move, so the vector leg of this stack's stand-in embedder finds it. The keyword leg reads
// a question in the organisation's default language, Swedish here, and needs every word, so a
// free English question finds nothing by its words. The unsupported question retrieves nothing
// in the seeded library. The stand-in model answers with the first sentence of each passage it
// was given and that passage's number.
const ANSWERED_QUESTION = 'Is research from third parties paid from a research payment account or jointly with execution under the conditions set out in the rules?';
const UNSUPPORTED_QUESTION = 'Do we need a licence for crypto custody?';
const RESEARCH = 'obl-research-payments';
const PENDING_OFFSET = 20;

function rows(page: Page) {
  return page.locator('[data-search-rows] > *');
}

/** Search lives in the inventory's search bar (D-104); Enter runs it. */
async function runSearch(page: Page, query: string): Promise<void> {
  if (!new URL(page.url()).pathname.startsWith('/inventory')) await page.goto('/inventory?group=none');
  const box = page.getByRole('searchbox', { name: 'Search the inventory' });
  await box.fill(query);
  await box.press('Enter');
  // Settle before reading a row: either a result or the no-match state.
  await expect(rows(page).first().or(page.getByRole('heading', { name: 'No match in the inventory' })).first()).toBeVisible();
}

/** Ask the question on the Ask page and wait for the answer to close, whichever it is. */
async function askQuestion(page: Page, question: string): Promise<void> {
  await page.getByRole('searchbox', { name: 'Question' }).fill(question);
  await page.getByRole('button', { name: 'Ask', exact: true }).click();
  await expect(page.locator('[data-ask-answer="done"], [data-ask-answer="none"]').first()).toBeVisible();
}

/** Every statement of the closed answer carries at least one citation number, and each
 * number is a source the answer lists. */
async function expectEveryStatementCited(page: Page): Promise<void> {
  const answer = page.locator('[data-ask-answer="done"]');
  const statements = answer.locator('[data-ask-statement]');
  await expect(statements.first()).toBeVisible();
  const sources = answer.getByRole('list', { name: 'Sources' }).getByRole('listitem');
  const listed = new Set(await sources.evaluateAll((items) => items.map((item) => item.getAttribute('value'))));
  for (const marks of await statements.locator('sup').allTextContents()) {
    const numbers = marks.split(',').map((mark) => mark.trim());
    expect(numbers.length).toBeGreaterThan(0);
    for (const number of numbers) {
      expect(number).toMatch(/^\d+$/);
      expect(listed.has(number)).toBe(true);
    }
  }
}

/** The statement resting on the research payment duty carries its pending change as a warning. */
async function expectPendingChangeFlagged(page: Page): Promise<void> {
  const pill = page.locator('[data-ask-answer="done"] [data-ask-statement]').getByText(`Change pending: ${dayText(PENDING_OFFSET)}`, { exact: true });
  await expect(pill).toBeVisible();
  await expect(pill).toHaveAttribute('data-pill', 'warning');
}

/** A source opens the obligation it cites. */
async function openCitedObligation(page: Page): Promise<void> {
  const sources = page.locator('[data-ask-answer="done"]').getByRole('list', { name: 'Sources' });
  await sources.getByRole('link', { name: /^FFFS 2017:2, / }).first().click();
  await expect(page).toHaveURL(/\/inventory\/obligations\/[0-9a-f-]{36}$/);
  await expect(page.locator(`[data-obligation="${RESEARCH}"] [data-header-pills]`)).toBeVisible();
}

test.describe('search journeys @seb', () => {
  test("SRC-S1: An identifier is won by keyword and a concept by vector in one query", async ({ page }) => {
    await signInAs(page, LOGINS.reader);

    // An identifier: FFFS 2017:2's own obligations come back matched by
    // their words, and the instrument's own name is the first pill.
    await runSearch(page, IDENTIFIER_QUERY);
    const first = rows(page).first();
    await expect(first).toContainText('FFFS 2017:2');
    await expect(first.getByText('Keyword match')).toBeVisible();

    // A concept: "nudge" is in no record, so no record holds every word, and the ESMA
    // warnings obligation still comes back, matched by its meaning.
    await runSearch(page, CONCEPT_QUERY);
    const concept = rows(page).first();
    await expect(concept).toContainText(CONCEPT_HIT);
    await expect(concept.getByText('Concept match')).toBeVisible();
  });

  test("SRC-S3: Filters come from vocabularies, \"as of\" picks the version, and each hit states its match kind", async ({ page }) => {
    await signInAs(page, LOGINS.reader);

    // The filters are the inventory's own, set in its Filters sheet; each is read
    // back from the URL before the next one is set: the sheet is controlled by the
    // URL, and a second change fired before the first one lands would otherwise
    // overwrite it.
    await page.goto('/inventory?group=none');
    await page.getByRole('button', { name: 'Filters', exact: true }).click();
    const sheet = page.getByRole('dialog', { name: 'Filters' });
    await sheet.getByRole('group', { name: 'Duty type' }).getByRole('button', { name: 'Reporting', exact: true }).click();
    await expect(page).toHaveURL(/dutyType=reporting/);
    const asOf = isoDay(0);
    await sheet.getByLabel('As of').fill(asOf);
    await expect(page).toHaveURL(new RegExp(`asOf=${asOf}`));
    await sheet.getByRole('button', { name: 'Done', exact: true }).click();
    await runSearch(page, 'report');

    // The search runs inside the filters: only the one reporting duty in our
    // scope comes back, and it states how it matched; a renamed vocabulary label
    // could never change this, since what travelled was the key.
    await expect(rows(page)).toHaveCount(1);
    const hit = rows(page).first();
    await expect(hit).toContainText('Report ISK standard income to Skatteverket every year');
    await expect(hit.getByText(/^(Keyword match|Concept match|Keyword and concept)$/)).toBeVisible();
  });

  test("SRC-S4: An answer cites every statement and flags pending changes", async ({ page }) => {
    // The AI log row the answer writes (purpose, model, input reference, output and
    // citations) is proved at the backend (apps/search/tests_scenarios.py::test_src_s4):
    // no screen shows it to a reader.
    await signInAs(page, LOGINS.reader);
    await page.goto('/ask');
    // The stream reaches the browser through the web server, on the page's own origin. That server
    // compresses what it passes on and would hold a compressed stream back until it ended, so the
    // answer says no-transform and arrives as it is, event by event.
    const stream = page.waitForResponse((response) => new URL(response.url()).pathname === '/api/v1/ask');
    await askQuestion(page, ANSWERED_QUESTION);
    const streamed = await stream;
    expect(new URL(streamed.url()).origin).toBe(new URL(page.url()).origin);
    expect(streamed.headers()['cache-control']).toBe('no-cache, no-transform');
    expect(streamed.headers()['content-encoding']).toBeUndefined();

    // Labelled AI output, read as of today since no date was set.
    const answer = page.locator('[data-ask-answer="done"]');
    await expect(answer.getByText(`Answer drafted by AI from inventory records only, as of ${dayText(0)}`, { exact: true })).toBeVisible();
    await expectEveryStatementCited(page);
    await expectPendingChangeFlagged(page);

    // "Wrong", with the reader's reason, is logged with the answer.
    await answer.getByRole('button', { name: 'Wrong', exact: true }).click();
    await answer.getByLabel('What is wrong?').fill('The answer misses the exemption for minor non-monetary benefits.');
    await answer.getByRole('button', { name: 'Send', exact: true }).click();
    await expect(answer.getByRole('status').getByText('Thank you. Your feedback is logged with the answer.', { exact: true })).toBeVisible();

    await openCitedObligation(page);
  });

  test("SRC-S5: A question without support returns \"no answer\"", async ({ page }) => {
    await signInAs(page, LOGINS.reader);
    await page.goto('/ask');
    await askQuestion(page, UNSUPPORTED_QUESTION);

    // No answer, and nothing invented in its place: no statement, no source.
    const none = page.locator('[data-ask-answer="none"]');
    await expect(none.getByRole('heading', { name: 'No answer in the inventory' })).toBeVisible();
    await expect(page.locator('[data-ask-statement]')).toHaveCount(0);
    await expect(page.getByRole('list', { name: 'Sources' })).toHaveCount(0);

    // "Search the inventory" opens the inventory's search bar over its one list of obligations,
    // and the question never reaches the address bar.
    await none.getByRole('button', { name: 'Search the inventory' }).click();
    await expect(page).toHaveURL(/\/inventory\?group=none$/);
    await expect(page.getByRole('searchbox', { name: 'Search the inventory' })).toBeVisible();
    expect(page.url()).not.toContain('crypto');
  });

  test.fixme("SRC-S7: Saved searches notify and show what changed since the last visit", async () => {
    // not built on the .NET stack: SRC-04 (saved searches)
  });

  test("SRC-S10 J-7 @smoke: search by identifier and by concept, then Ask with citations and \"as of\"", async ({ page }) => {
    await signInAs(page, LOGINS.reader);

    // The identifier hit is first, won by its words.
    await runSearch(page, IDENTIFIER_QUERY);
    await expect(rows(page).first()).toContainText('FFFS 2017:2');
    await expect(rows(page).first().getByText('Keyword match')).toBeVisible();

    // The concept hit is relevant, found by its meaning.
    await runSearch(page, CONCEPT_QUERY);
    await expect(rows(page).first()).toContainText(CONCEPT_HIT);
    await expect(rows(page).first().getByText('Concept match')).toBeVisible();

    // Ask, on its own page, as of a day ahead of today and before the pending change takes effect.
    await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Ask', exact: true }).click();
    await expect(page).toHaveURL(/\/ask$/);
    const asOf = isoDay(10);
    await page.getByLabel('As of').fill(asOf);
    await expect(page).toHaveURL(new RegExp(`asOf=${asOf}`));
    await askQuestion(page, ANSWERED_QUESTION);

    const answer = page.locator('[data-ask-answer="done"]');
    await expect(answer.getByText(`Answer drafted by AI from inventory records only, as of ${dayText(10)}`, { exact: true })).toBeVisible();
    await expectEveryStatementCited(page);
    await expectPendingChangeFlagged(page);
    await openCitedObligation(page);
  });
});
