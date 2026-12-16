import type { Locator, Page } from '@playwright/test';

import { expect, test } from './support/api-guard';
import { openCase as openCaseByKey } from './support/cases-work';
import { allowRegisterEntryPending, openObligation, signInElsewhere } from './support/obligation-page';
import { LOGINS, signInAs, signOut } from './support/sign-in';

// collab: the @e2e scenarios from backend/apps/collab/app.md (playbook Appendix B).
// Each stays test.fixme until its chunk builds the journey; the scenario ID in
// the title is what the requirements coverage gates look for. Never delete a
// stub: un-fixme it when the journey is real.

// The people of the seeded roster (backend-dotnet, Seed/e2e-logins.json), by the name the screens show.
const OFFICER = LOGINS.complianceOfficer.name;
const OWNER = LOGINS.owner.name;
const CONTRIBUTOR = LOGINS.contributor.name;
const READER = LOGINS.reader.name;
const ADMIN = LOGINS.admin.name;
const APPROVER = LOGINS.approver.name;

// The seeded case COL-S1 comments on (backend-dotnet, Seed/E2ESeed.Cases.cs and
// E2ESeed.Collab.cs): data, not catalog copy.
const COL_S1 = { stableKey: 'chg-e2e-case-comment', title: 'FI amends the custody rules for client assets', mention: READER };

/** A worked case's change page, from the feed's In progress tab, searched by its title. */
async function openCaseChange(page: Page, stableKey: string, title: string): Promise<void> {
  await page.goto('/watch?scope=all');
  await page.getByRole('tab', { name: 'In progress' }).click();
  await page.getByRole('searchbox', { name: 'Search these changes' }).fill(title);
  await page.getByRole('button', { name: 'Search', exact: true }).click();
  await page.locator(`[data-change-rows] [data-change="${stableKey}"]`).click();
  await expect(page).toHaveURL(/\/watch\/[0-9a-f-]{36}$/);
  await expect(page.locator(`[data-change="${stableKey}"]`)).toBeVisible();
}

test.describe('collab journeys @seb', () => {
  test("COL-S1: A comment with a mention notifies the mentioned person", async ({ page }) => {
    // Given a case and a contributor with comments.write
    await signInAs(page, LOGINS.contributor);
    await openCaseChange(page, COL_S1.stableKey, COL_S1.title);
    const panel = page.locator('[data-comments-panel="change_case"]');
    await expect(panel).toBeVisible();

    // When they comment "@Oskar can you check the custody angle?", picking Oskar from the list
    const box = panel.getByLabel('Add a comment');
    await box.click();
    await box.pressSequentially('@Osk');
    await page.getByRole('listbox', { name: 'People to mention' }).getByRole('option', { name: new RegExp(`^${COL_S1.mention}`) }).click();
    await box.press('End');
    await box.pressSequentially('can you check the custody angle?');
    const posted = page.waitForResponse((r) => r.url().endsWith('/api/v1/comments') && r.request().method() === 'POST');
    await panel.getByRole('button', { name: 'Comment', exact: true }).click();
    const response = await posted;
    expect(response.status()).toBe(201);
    const created = (await response.json()) as { id: string; undeliveredMentions: unknown[] };
    expect(created.undeliveredMentions).toEqual([]);

    // Then the comment is stored against the case and shows in its thread
    await expect(panel.locator('[data-comment-list] li').filter({ hasText: `${COL_S1.mention} can you check the custody angle?` }).first()).toBeVisible();

    // And Oskar receives a notification naming the case
    await signOut(page);
    await signInAs(page, LOGINS.reader);
    await page.goto('/notifications');
    await expect(page.getByRole('heading', { level: 1, name: 'Notifications' })).toBeVisible();
    const told = page.locator('[data-notification-id]').filter({ hasText: COL_S1.title }).first();
    await expect(told).toBeVisible();
    await expect(told).toContainText('Mention');
  });

  test.fixme("COL-S2: Reminders, escalation and the digest reach people in their language", async () => {
    // pending: COL-S2 (COL-02) on the SEB stack. The reminder, escalation and digest jobs are
    // built and CollabTests.cs and CasesTests.cs prove their rules, but the worker runs them
    // only in the organisation's send hour (REMINDER_SEND_HOUR, DIGEST_SEND_HOUR) and the digest
    // only on its weekday, and this edition has no way to run them on demand: the other
    // edition's journey called `manage.py e2e_collab_jobs` through a script that is gone. The
    // journey comes back with a command of the .NET image that runs the three jobs now,
    // refused outside E2E_MODE, and a seeded case with an action due in three days and one
    // five days overdue, both owned by the Swedish-speaking member.
  });

  test.fixme("COL-S4: A user follows a record and hears about changes", async () => {
    // pending: COL-S4 (COL-03). Following a record is not built in either edition: COL-03 is
    // "pending" in backend/apps/collab/app.md, with no route and no screen.
  });
});

// c8-ui-links-history-participants: the obligations of COL-S6 and COL-S7, as the seed names them.
const NO_ENTRY_OBLIGATION = 'obl-idd-demands-needs';
const PARTICIPATION_OBLIGATION = 'obl-costs-charges';
// c8-ui-mywork: the obligation the seeded comments are on (CommentedObligation in E2ESeed.Collab.cs).
const DORA_REGISTER = 'Keep a register of information on ICT third-party arrangements';
// c9-fe-case-participants: COL-S9's case, as the seed names it (ParticipationChange in E2ESeed.Collab.cs).
const CASE_PARTICIPATION_CHANGE = 'chg-e2e-case-participants';

/** Opens COL-S9's case by its stable key and returns the change's id. */
async function openCase(page: Page): Promise<string> {
  const changeId = await openCaseByKey(page, CASE_PARTICIPATION_CHANGE);
  await expect(page.locator(`[data-change="${CASE_PARTICIPATION_CHANGE}"] [data-participants-panel]`)).toBeVisible();
  return changeId;
}

/** Adds one person or team through the picker and returns the new participant's id. */
async function addParticipant(page: Page, panel: Locator, search: string, name: RegExp): Promise<string> {
  await panel.getByRole('button', { name: 'Add a participant' }).click();
  const dialog = page.getByRole('dialog', { name: 'Add a participant' });
  await dialog.getByRole('searchbox', { name: 'Person or team' }).fill(search);
  await dialog.getByRole('radio', { name }).click();
  const added = page.waitForResponse((r) => r.url().endsWith('/participants') && r.request().method() === 'POST');
  await dialog.getByRole('button', { name: 'Add' }).click();
  const response = await added;
  expect(response.status()).toBe(201);
  await expect(dialog).toBeHidden();
  return ((await response.json()) as { id: string }).id;
}

// PRD 0.3: participants on register entries and cases (COL-04) and the
// comments and mentions panel on My work (COL-01, HOM-05). Each stays
// test.fixme until the task in docs/plans/briefs/FEATURES_0_3_TASKS.md lands.
test.describe('participants, comments and mentions @seb', () => {
  // c8-ui-links-history-participants: the compliance officer adds the administrator, whose
  // role reads the register and cannot edit it, and the team Legal to an obligation the
  // organisation has no register entry for yet (no row of E2ESeed.Register.cs names it).
  test("COL-S6: A person or a team is added to a register entry, audited, and gains no access", async ({ page, apiGuard, browser }, testInfo) => {
    allowRegisterEntryPending(apiGuard);
    await signInAs(page, LOGINS.complianceOfficer);
    await openObligation(page, NO_ENTRY_OBLIGATION);
    const panel = page.locator('[data-participants-panel]');
    await expect(panel.locator('[data-participants-empty]').or(panel.locator('[data-participant-id]')).first()).toBeVisible();
    const added: string[] = [];

    try {
      added.push(await addParticipant(page, panel, 'Sara', new RegExp(`^${ADMIN}`)));
      added.push(await addParticipant(page, panel, 'Legal', /^Legal/));
      const person = panel.locator(`[data-participant-id="${added[0]}"]`);
      await expect(person).toContainText(ADMIN);
      await expect(person).toContainText(new RegExp(`Added .+ by ${OFFICER}`));
      const legal = panel.locator(`[data-participant-id="${added[1]}"]`);
      await expect(legal.getByText('Team', { exact: true })).toBeVisible();
      await expect(legal).toContainText(new RegExp(`Added .+ by ${OFFICER}`));

      // Adding the administrator again is refused by its code, in place.
      apiGuard.allow(/\/participants$/, 409, 'COL-S6 adds the administrator a second time on purpose');
      await panel.getByRole('button', { name: 'Add a participant' }).click();
      const dialog = page.getByRole('dialog', { name: 'Add a participant' });
      await dialog.getByRole('searchbox', { name: 'Person or team' }).fill('Sara');
      await dialog.getByRole('radio', { name: new RegExp(`^${ADMIN}`) }).click();
      await dialog.getByRole('button', { name: 'Add' }).click();
      await expect(dialog.getByText(`${ADMIN} already takes part in this obligation.`)).toBeVisible();
      await dialog.getByRole('button', { name: 'Cancel' }).click();

      // Taking part granted the administrator nothing: they may leave their own row, and still
      // cannot add, remove anyone else or write how the organisation reads the rule.
      const adminPage = await signInElsewhere(browser, testInfo.project.use.baseURL, apiGuard, LOGINS.admin);
      await openObligation(adminPage, NO_ENTRY_OBLIGATION);
      const hisPanel = adminPage.locator('[data-participants-panel]');
      const own = hisPanel.locator(`[data-participant-id="${added[0]}"]`);
      await expect(own.getByText('You', { exact: true })).toBeVisible();
      await expect(own.getByRole('button', { name: 'Leave' })).toBeVisible();
      await expect(hisPanel.locator(`[data-participant-id="${added[1]}"]`).getByRole('button')).toHaveCount(0);
      await expect(hisPanel.getByRole('button', { name: 'Add a participant' })).toHaveCount(0);
      await expect(adminPage.locator('[data-history-panel] [data-reading]')).toBeVisible();
      await expect(adminPage.locator('[data-history-panel]').getByRole('button', { name: /^Write (our reading|a new version)$/ })).toHaveCount(0);
      await adminPage.context().close();
    } finally {
      for (const id of added) {
        const row = panel.locator(`[data-participant-id="${id}"]`);
        if ((await row.count()) === 0) continue;
        await row.getByRole('button', { name: 'Remove' }).click();
        await expect(row).toHaveCount(0);
      }
    }
  });

  // c8-ui-links-history-participants: the Reader the seed made a participant of the costs and
  // charges duty (ParticipationObligation in E2ESeed.Collab.cs).
  test("COL-S7: A participant leaves a register entry on their own", async ({ page, apiGuard, browser }, testInfo) => {
    allowRegisterEntryPending(apiGuard);
    await signInAs(page, LOGINS.reader);
    await openObligation(page, PARTICIPATION_OBLIGATION);
    const panel = page.locator('[data-participants-panel]');
    const own = panel.locator('[data-participant-id]').filter({ hasText: READER });
    let left = false;

    try {
      await expect(own).toHaveCount(1);
      await expect(own.getByText('You', { exact: true })).toBeVisible();
      await expect(own).toContainText(new RegExp(`Added .+ by ${OFFICER}`));
      // A Reader cannot add, and is offered nothing on anyone else's row.
      await expect(panel.getByRole('button', { name: 'Add a participant' })).toHaveCount(0);
      await expect(panel.getByRole('button', { name: 'Remove' })).toHaveCount(0);

      const leaving = page.waitForResponse((r) => r.url().includes('/participants/') && r.request().method() === 'DELETE');
      await own.getByRole('button', { name: 'Leave' }).click();
      expect((await leaving).status()).toBe(204);
      left = true;
      await expect(own).toHaveCount(0);
      await page.reload();
      await expect(panel.locator('[data-participants-empty]').or(panel.locator('[data-participant-id]')).first()).toBeVisible();
      await expect(own).toHaveCount(0);
    } finally {
      // The compliance officer puts the Reader back, as the seed had it.
      if (left) {
        const officer = await signInElsewhere(browser, testInfo.project.use.baseURL, apiGuard, LOGINS.complianceOfficer);
        await openObligation(officer, PARTICIPATION_OBLIGATION);
        await addParticipant(officer, officer.locator('[data-participants-panel]'), 'Oskar', new RegExp(`^${READER}`));
        await officer.context().close();
      }
    }
  });

  // c9-fe-case-participants: the case for the securities lending change, being assessed, with
  // the team Legal, the owner Johan Berg and the Reader taking part, each added by the
  // compliance officer (Participations in E2ESeed.Collab.cs). The contributor holds
  // cases.contribute but not register.edit. One organisation: the steps about a second bank
  // are gone, as the scenario's SEB edition line says.
  test("COL-S9: Case participants are managed by those who contribute, and refused across tenants", async ({ page, apiGuard, browser }, testInfo) => {
    await signInAs(page, LOGINS.contributor);
    const changeId = await openCase(page);
    const panel = page.locator('[data-participants-panel]');
    const named = (name: string) => panel.locator('[data-participant-id]').filter({ has: page.getByRole('heading', { name, exact: true }) });
    const writes: string[] = [];
    page.on('request', (r) => {
      if (/\/api\/v1\/participants/.test(r.url()) && r.method() !== 'GET') writes.push(r.method());
    });
    let added: string | null = null;
    let johanRemoved = false;
    let readerLeft = false;
    let teamAdded = false;

    try {
      // The owner sits read-only above the list; each row names who added it.
      await expect(panel.locator('[data-participant-owners]')).toContainText(LOGINS.ownerApprover.name);
      await expect(panel.locator('[data-participant-owners]').getByRole('button')).toHaveCount(0);
      await expect(named('Legal').getByText('Team', { exact: true })).toBeVisible();
      await expect(named('Legal')).toContainText(new RegExp(`Added .+ by ${OFFICER}`));

      // When the contributor adds the approver, the answer is 201.
      added = await addParticipant(page, panel, 'Maria', new RegExp(`^${APPROVER}`));
      await expect(panel.locator(`[data-participant-id="${added}"]`)).toContainText(new RegExp(`Added .+ by ${CONTRIBUTOR}`));

      // When they remove Johan Berg, the answer is 204.
      const removing = page.waitForResponse((r) => r.url().includes('/participants/') && r.request().method() === 'DELETE');
      await named(OWNER).getByRole('button', { name: 'Remove' }).click();
      expect((await removing).status()).toBe(204);
      johanRemoved = true;
      await expect(named(OWNER)).toHaveCount(0);

      // The assessment's contributor teams are the team participants, one call per change.
      const teams = page.locator('[data-contributor-teams]');
      await expect(teams.getByText('Legal', { exact: true })).toBeVisible();
      writes.length = 0;
      await teams.getByRole('button', { name: 'Add a team' }).click();
      const dialog = page.getByRole('dialog', { name: 'Add a contributor team' });
      await dialog.getByRole('radio', { name: /^Retail compliance/ }).click();
      const teamAdd = page.waitForResponse((r) => r.url().endsWith('/participants') && r.request().method() === 'POST');
      await dialog.getByRole('button', { name: 'Add' }).click();
      expect((await teamAdd).status()).toBe(201);
      teamAdded = true;
      await expect(dialog).toBeHidden();
      await expect(named('Retail compliance')).toHaveCount(1);
      const teamRemove = page.waitForResponse((r) => r.url().includes('/participants/') && r.request().method() === 'DELETE');
      await teams.getByRole('button', { name: 'Remove Retail compliance' }).click();
      expect((await teamRemove).status()).toBe(204);
      teamAdded = false;
      await expect(named('Retail compliance')).toHaveCount(0);
      expect(writes).toEqual(['POST', 'DELETE']);

      // A Reader who takes part may only leave their own row.
      const reader = await signInElsewhere(browser, testInfo.project.use.baseURL, apiGuard, LOGINS.reader);
      await reader.goto(`/watch/${changeId}`);
      const theirs = reader.locator('[data-participants-panel]');
      const own = theirs.locator('[data-participant-id]').filter({ has: reader.getByRole('heading', { name: READER, exact: true }) });
      await expect(own.getByText('You', { exact: true })).toBeVisible();
      await expect(theirs.getByRole('button', { name: 'Add a participant' })).toHaveCount(0);
      await expect(theirs.getByRole('button', { name: 'Remove' })).toHaveCount(0);
      const leaving = reader.waitForResponse((r) => r.url().includes('/participants/') && r.request().method() === 'DELETE');
      await own.getByRole('button', { name: 'Leave' }).click();
      expect((await leaving).status()).toBe(204);
      readerLeft = true;
      await expect(own).toHaveCount(0);
      await reader.context().close();
    } finally {
      // The compliance officer puts the case's participants back, as the seed had them.
      if (added !== null || johanRemoved || readerLeft || teamAdded) {
        const officer = await signInElsewhere(browser, testInfo.project.use.baseURL, apiGuard, LOGINS.complianceOfficer);
        await officer.goto(`/watch/${changeId}`);
        const theirs = officer.locator('[data-participants-panel]');
        await expect(theirs.locator('[data-participant-id]').first()).toBeVisible();
        for (const name of [APPROVER, 'Retail compliance']) {
          const row = theirs.locator('[data-participant-id]').filter({ has: officer.getByRole('heading', { name, exact: true }) });
          if ((await row.count()) === 0) continue;
          await row.getByRole('button', { name: 'Remove' }).click();
          await expect(row).toHaveCount(0);
        }
        if (johanRemoved) await addParticipant(officer, theirs, 'Johan', new RegExp(`^${OWNER}`));
        if (readerLeft) await addParticipant(officer, theirs, 'Oskar', new RegExp(`^${READER}`));
        await officer.context().close();
      }
    }
  });

  // c8-ui-mywork. The scenario's Anna is the seeded Reader, Oskar Lund, mentioned on a case by
  // the compliance officer and on the DORA register by the contributor; the author of My
  // comments is the owner, Johan Berg, whose case comment stands and whose other was deleted;
  // Johan-without-cases.read is a library editor, Ida Holm, who holds no role in the
  // organisation and is mentioned on the same case (Comments in E2ESeed.Collab.cs). That the
  // log, the audit row and the outbox never hold the text is proved in CollabTests.cs.
  test("COL-S12: My comments and mentions are found on My work, limited to what I can read, and never logged", async ({ page, apiGuard, browser }, testInfo) => {
    allowRegisterEntryPending(apiGuard);
    await signInAs(page, LOGINS.reader);
    await page.goto('/work');
    const panel = page.locator('[data-my-comments-panel]');
    await expect(panel.getByRole('tab', { name: 'Mentions' })).toHaveAttribute('aria-selected', 'true');
    const onCase = panel.locator('[data-my-comment]').filter({ hasText: `${OFFICER} mentioned you` });
    await expect(onCase).toHaveCount(1);
    await expect(panel.locator('[data-my-comment]').filter({ hasText: `${CONTRIBUTOR} mentioned you` }).getByRole('link', { name: DORA_REGISTER })).toBeVisible();

    // The mention links to the case, where the comment was written and where a reply is.
    await onCase.getByRole('link').click();
    await expect(page).toHaveURL(/\/watch\/[^/?]+$/);
    const thread = page.locator('[data-comments-panel="change_case"]');
    await expect(thread.getByText('Everyone in your organisation can read comments.')).toBeVisible();

    // My comments: the owner's own, newest first; the one he deleted is gone.
    const johan = await signInElsewhere(browser, testInfo.project.use.baseURL, apiGuard, LOGINS.owner);
    await johan.goto('/work');
    const his = johan.locator('[data-my-comments-panel]');
    await his.getByRole('tab', { name: 'My comments' }).click();
    await expect(his.getByRole('tab', { name: 'My comments' })).toHaveAttribute('aria-selected', 'true');
    await expect(his.locator('[data-my-comment]').first()).toBeVisible();
    await expect(his.locator('[data-my-comment]').filter({ hasText: DORA_REGISTER })).toHaveCount(0);
    await johan.context().close();

    // A role without cases.read gets no case comment, and is told cases are held back.
    const editor = await signInElsewhere(browser, testInfo.project.use.baseURL, apiGuard, LOGINS.editor);
    await editor.goto('/work');
    const limited = editor.locator('[data-my-comments-panel]');
    await expect(limited.getByText('Cases are not shown here, because your role cannot open them')).toBeVisible();
    await expect(limited.locator('[data-my-comment]').filter({ hasText: `${OFFICER} mentioned you` })).toHaveCount(0);
    await expect(editor.getByText('Changes are not shown here, and are left out of the counts, because your role cannot open them.')).toBeVisible();
    await editor.context().close();
  });
});
