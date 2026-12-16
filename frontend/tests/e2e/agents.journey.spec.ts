import type { APIRequestContext, APIResponse } from '@playwright/test';

import { allowAccessStepUps, enableEntryReach, registerEntry, registerEntryIdentity, revokeEntry, switchTenantReachOff, switchTenantReachOn } from './support/agent-access';
import {
  answered,
  currentPill,
  openDefinition,
  publishVersion,
  registerAgentIdentity,
  revokeAgentIdentity,
  sessionApi,
  SWEEPER_RUN_ON_V1,
  SWEEPER_RUN_ON_V2,
  versionRow,
} from './support/agent-console';
import {
  agentCard,
  allowStopAfterTheRunEnded,
  changeSchedule,
  lockAiSwitch,
  openAgents,
  restoreSeededAgent,
  SEEDED_AGENT,
  SEEDED_CAP,
  setCap,
  setOrganisationAi,
  stopRun,
  unlockAiSwitch,
} from './support/agent-controls';
import { askForRetag, askOurAgent } from './support/agent-requests';
import { expect, test } from './support/api-guard';
import { seededIsoDay } from './support/dates';
import { machineAs, newApplicationId } from './support/machine';
import { allowStepUp, LOGINS, restrictedScreen, signInAs, signOut } from './support/sign-in';
import { approveQueueProposal } from './support/watch';

// agents: the @e2e scenarios from backend/apps/agents/app.md on the SEB edition's stack. There
// is one organisation, and an agent holds no key: it calls with its own workload identity,
// which a person registers with a fresh Entra ID sign-in (docs/seb/SPEC.md 4.2). On this
// stack that identity is an Entra ID application of the stand-in provider, which gives it a
// token of its own (support/machine.ts). The library team's agents are the platform's.
//
// AGT-S10 (J-4) versions its own duty (Seed/E2ESeed.Agents.cs, SweptObligation), which no
// other spec or seed names; everything it files carries the attempt's own stable key, title
// and date, so a retry never merges into or asserts an earlier attempt's rows.

const J4_OBLIGATION = 'obl-trading-order-recording-policy';
const J4_OBLIGATION_TITLE = 'Keep a written policy for recording telephone conversations and electronic communications';
// Version 1 as the seed holds it; the new version keeps it and adds one sentence.
const J4_SUMMARY = {
  sv: 'Företaget har en skriftlig policy för inspelning av telefonsamtal och elektronisk kommunikation som rör kundorder, anger vilka samtal och vilken kommunikation som omfattas och följer upp att inspelningarna sparas.',
  en: 'The firm keeps a written policy for recording telephone conversations and electronic communications that relate to client orders, names the conversations and communications in scope, and monitors that the records are kept.',
};
const J4_SOURCE = 'https://www.fi.se/';
const J4_MODEL = 'agent pipeline 0.4';
// What one sweep spends (ID-10): open and close its run, read the terms, find the duty,
// register the change, file the proposal. Nothing reaches the library but through the queue.
const J4_SCOPES = ['agent-runs:write', 'library:read', 'search:read', 'changes:write', 'proposals:write'];

// J-11's trading world as Seed/E2ESeed.Agents.cs seeds it.
const J11 = {
  department: 'Trading',
  team: 'trading',
  tradingObligations: ['obl-trading-order-routing-best-result', 'obl-trading-algo-pre-trade-controls'],
  cardObligation: 'obl-cards-interchange-caps',
} as const;
const J11_PURPOSE = 'Builds the order-routing service.';
// An order router that also touches card issuing, which a Trading entry cannot see.
const J11_DESCRIPTION = 'A new order-routing service that also issues virtual cards to trading clients';
type WhatApplies = {
  scope: { entry: { name: string }; departments: { name: string }[]; narrowed: boolean; asOf: string };
  summary: { status: string; aiGenerated: boolean; notice: string; text: string | null; citations: string[] };
  items: { stableKey: string; refLabel: string; instrument: { shortName: string }; decision: { applicability: string; applicabilityReason: string | null; interpretation: string | null } | null }[];
  total: number;
  registerRead: string;
  outsideScope: { terms: { dimension: { label: string }; term: { label: string } }[]; advice: string | null };
};

const escapeRegExp = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/** One agent write: JSON under a fresh Idempotency-Key, as the sweeper sends it. */
function write(data: unknown) {
  return { data, headers: { 'Idempotency-Key': crypto.randomUUID() } };
}

/** The answer's body once its status is the one expected; the problem's own words otherwise. */
async function send<T = unknown>(call: Promise<APIResponse>, status: number): Promise<T> {
  const response = await call;
  expect(response.status(), `${response.url()} answered ${await response.text()}`).toBe(status);
  return (await response.json()) as T;
}

test.describe('agents journeys @seb', () => {
  // AGT-S6, ACC-S6 and ACC-S13 take the AI switch's lock (support/agent-controls.ts); it is
  // given back after each journey, on failure too.
  test.afterEach(unlockAiSwitch);

  test('AGT-S4: Agent definitions are versioned and owned by the platform', async ({ page, apiGuard }, testInfo) => {
    // AGT-03, ADM-02: the platform administrator of the library team publishes the sweeper's
    // next version from the folder the E2E stack ships (support/start-backend-seb.sh: the
    // shipped versions, then five fixtures, one per attempt), with a fresh Entra ID sign-in;
    // the seeded runs keep the versions they started under; an organisation administrator
    // reaches no definition but the list. Publishing only adds a version, so there is nothing
    // to restore: a retry publishes the next folder.
    test.setTimeout(120_000);
    allowStepUp(apiGuard, /\/agent-definitions\/watch-sweeper\/versions$/);
    const note = `Reads the new FFFS index page first (attempt ${testInfo.retry}).`;

    await signInAs(page, LOGINS.platform);
    await page.goto('/console/agents');
    await page.locator('[data-agent-definition="watch-sweeper"]').getByRole('link').click();
    await expect(page).toHaveURL(/\/console\/agents\/watch-sweeper$/);
    // Settle the link's own read first: openDefinition loads the page again, and a read still
    // in flight from the click would be the response it waits for.
    await expect(page.locator('[data-agent-versions] [data-agent-version]').first()).toBeVisible();
    const before = await openDefinition(page, 'watch-sweeper');
    expect(before).toEqual(expect.arrayContaining([1, 2]));
    const current = Math.max(...before);
    const next = current + 1;

    await publishVersion(page, LOGINS.platform, next, note);
    // The list grows by the one version, which is now the current one, with its note.
    await expect(page.locator('[data-agent-versions] [data-agent-version]')).toHaveCount(before.length + 1);
    const row = versionRow(page, next);
    await expect(currentPill(row)).toBeVisible();
    await expect(row).toContainText(note);
    await expect(row).toContainText(`agents/watch-sweeper/v${next}`);
    await expect(currentPill(versionRow(page, current))).toHaveCount(0);

    // Earlier runs still name the version they started under, by exact text: the second
    // fact of each run's line, after its start.
    const facts = (runId: string) => page.locator(`[data-platform-runs] [data-run-id="${runId}"] > span`).first();
    await expect(facts(SWEEPER_RUN_ON_V1)).toHaveText(/^[^·]+ · Version 1 · \d+ min · /);
    await expect(facts(SWEEPER_RUN_ON_V2)).toHaveText(/^[^·]+ · Version 2 · \d+ min · /);

    // An organisation administrator: no way to the definitions, the client gate by address,
    // and the server's own 403 naming the permission on every definition route but the list.
    await signOut(page);
    await signInAs(page, LOGINS.admin);
    await expect(page.locator('a[href^="/console/agents"]')).toHaveCount(0);
    await page.goto('/console/agents/watch-sweeper');
    await expect(restrictedScreen(page)).toContainText('Needs agent definitions manage');
    apiGuard.allow(/\/agent-definitions\/watch-sweeper(\/.*)?$/, 403, 'an organisation administrator reaches no agent definition (agent_definitions.manage)');
    const api = sessionApi(page);
    await answered(api.get('/agent-definitions'), 200);
    for (const call of [
      api.get('/agent-definitions/watch-sweeper'),
      api.post('/agent-definitions/watch-sweeper/versions', { versionNo: 9, changeNote: 'Not ours to publish.' }),
      api.post('/agent-definitions/watch-sweeper/versions/1/retire', {}),
    ]) {
      const refused = await answered<{ code: string; requiredPermission: string }>(call, 403);
      expect(refused).toMatchObject({ code: 'permission_denied', requiredPermission: 'agent_definitions.manage' });
    }
  });

  // AGT-S5, AGT-S6 and AGT-S7 steer the organisation's one seeded agent and its cap, so they
  // run one after the other rather than beside each other.
  test.describe('the organisation steers its own agent', () => {
    test.describe.configure({ mode: 'serial' });

    test('AGT-S5: A tenant controls its agents without touching their instructions', async ({ page, apiGuard }) => {
      // AGT-04: an administrator steers the organisation's own agent; the library team's watch
      // has no control. The screen offers the organisation's one market, Sweden, so the scope
      // is narrowed to it; the integration test narrows it by the API. A cadence above the
      // setting AGENT_MIN_CADENCE (weekly) is refused with the code above_plan_limit.
      test.setTimeout(120_000);
      apiGuard.allow(/\/api\/v1\/agents\/[^/]+$/, 422, 'a cadence more frequent than the setting allows answers above_plan_limit');
      allowStopAfterTheRunEnded(apiGuard);
      await signInAs(page, LOGINS.admin);
      try {
        const card = await openAgents(page);

        // What the library's agents watch carries no control and no spend.
        const watch = page.locator('[data-platform-watch]');
        await expect(watch.getByRole('heading', { name: "What the library's agents watch" })).toBeVisible();
        await expect(watch.getByRole('button')).toHaveCount(0);
        await expect(watch).not.toContainText('€');

        // Switch it on, weekly, over Sweden alone, with room under the cap.
        await card.getByRole('button', { name: 'Switch off' }).click();
        await expect(card.getByText('Switched off. Nothing runs until it is switched on again.')).toBeVisible();
        await card.getByRole('button', { name: 'Switch on' }).click();
        await expect(card.getByText('Switched on.')).toBeVisible();
        await changeSchedule(card, 'Weekly', ['Sweden']);
        await expect(card.getByText('Saved.')).toBeVisible();
        await expect(card.locator('dd').filter({ hasText: /^Sweden$/ })).toBeVisible();
        await setCap(page, '40.00');

        // "Run now" opens a run, Recent runs lists it beside the runs before it with what each
        // found and cost, and "Stop run" interrupts it. The stand-in runner does no work, so
        // the worker closes a run at its next turn, at most half a minute after it opened; a
        // stop that comes after that is told the run had finished. The stop is tried on a new
        // run until one lands, at most three times.
        const runs = card.locator('[data-run-id]');
        let stopped = false;
        for (let attempt = 0; attempt < 3 && !stopped; attempt += 1) {
          const before = await runs.evaluateAll((rows) => rows.map((row) => row.getAttribute('data-run-id')));
          const queued = page.waitForResponse((r) => /\/api\/v1\/agents\/[^/]+\/runs$/.test(r.url()) && r.request().method() === 'POST');
          await card.getByRole('button', { name: 'Run now' }).click();
          const run = (await (await queued).json()) as { id: string; status: string };
          expect(run.status).toBe('running');
          expect(before).not.toContain(run.id);
          await expect(card.getByText('Run started. It is at the top of Recent runs.')).toBeVisible();
          const row = card.locator(`[data-run-id="${run.id}"]`);
          await expect(row).toBeVisible();
          await expect(runs.filter({ hasText: /\d+ findings?|no findings/ }).first()).toBeVisible();
          await expect(runs.filter({ hasText: /€\s?\d/ }).first()).toBeVisible();
          if (!(await card.getByRole('button', { name: 'Stop run' }).isVisible())) continue;
          stopped = await stopRun(card);
          await expect(row).not.toHaveAttribute('data-run-state', 'running');
          if (stopped) await expect(row.locator('[data-pill]', { hasText: /^Stopped$/ })).toBeVisible();
        }
        expect(stopped, 'a stop reached a running run within three runs').toBe(true);
        await expect(card.getByRole('button', { name: 'Stop run' })).toHaveCount(0);

        // A cadence above the setting is refused and nothing changes.
        await changeSchedule(card, 'Daily', ['Sweden']);
        await expect(card.getByText('Our plan does not allow this, so nothing changed.')).toBeVisible();
        await page.reload();
        await expect(agentCard(page).locator('dd').first()).toContainText('Weekly');
      } finally {
        await restoreSeededAgent(page);
      }
    });

    test('AGT-S6: The budget cap pauses runs and the AI off switch stops every model call', async ({ page, apiGuard }) => {
      // AGT-04. The organisation's seeded runs put the month's spend just under its cap; the
      // library team's runs are never counted. The AI switch is the whole organisation's, and
      // every summary an agent access journey of this file drafts adds to the spend, so the
      // journey holds the lock those journeys take from start to end, and switches AI on
      // again whatever happens. That the administrators are told when the schedule pauses an
      // agent is the integration test's: no journey waits for the worker.
      test.setTimeout(120_000);
      apiGuard.allow(/\/api\/v1\/agents\/[^/]+\/runs$/, 422, 'a run that could pass the monthly cap answers budget_cap_reached');
      allowStepUp(apiGuard, /\/api\/v1\/tenant\/ai$/);
      apiGuard.allow(/\/api\/v1\/ask$/, 403, 'Ask answers feature_off while the organisation has AI off');
      allowStopAfterTheRunEnded(apiGuard);
      await lockAiSwitch();
      await signInAs(page, LOGINS.admin);
      try {
        const card = await openAgents(page);

        // "Spend this month" is the organisation's own: its seeded runs (6.25) and the logged
        // model calls of its agents, which grow by a cent or two whenever an agent access
        // journey of this file asks what applies, so the figure is read, not fixed. It stays
        // under the 7.00 cap, which the library team's seeded runs this month (3.05 or more)
        // would have taken it past: they are not counted.
        const spend = page.locator('[data-spend]');
        await expect(spend).toHaveText(/^€\d+\.\d{2} of €7\.00$/);
        const spent = Number(/^€(\d+\.\d{2})/.exec((await spend.textContent()) ?? '')?.[1]);
        expect(spent).toBeGreaterThanOrEqual(6.25);
        expect(spent).toBeLessThan(7);
        await expect(page.locator('[data-agent-budget]')).toContainText("Our own agents only. The library's agents have a budget of their own and are not counted here.");
        await setCap(page, SEEDED_CAP);

        // A run that could take the month past the cap is not started.
        const runs = card.locator('[data-run-id]');
        await expect(runs.first()).toBeVisible();
        const before = await runs.count();
        const refused = page.waitForResponse((r) => /\/api\/v1\/agents\/[^/]+\/runs$/.test(r.url()) && r.request().method() === 'POST');
        await card.getByRole('button', { name: 'Run now' }).click();
        expect(((await (await refused).json()) as { code: string }).code).toBe('budget_cap_reached');
        await expect(card.getByText("This month's cap is reached, so nothing more runs until next month or until the cap is raised.")).toBeVisible();
        await expect(card.locator('[data-run-state="running"]')).toHaveCount(0);
        await expect(runs).toHaveCount(before);
        await expect(spend).toHaveText(`€${spent.toFixed(2)} of €7.00`);
      } finally {
        await restoreSeededAgent(page);
      }

      // The administrator switches all AI features off.
      try {
        await setOrganisationAi(page, LOGINS.admin, false);

        // None of the organisation's own agents runs, and the library's agents keep running.
        await page.goto('/admin/agents');
        await expect(page.locator('[data-ai-enabled="false"]')).toContainText("so our own agents do not run. The library's agents keep running.");
        await expect(page.locator('[data-platform-agent="watch-sweeper"]')).not.toContainText('Not scheduled');

        // Ask answers feature_off before a model is asked.
        await page.goto('/ask');
        const asked = page.waitForResponse((r) => r.url().endsWith('/api/v1/ask') && r.request().method() === 'POST');
        await page.getByRole('searchbox', { name: 'Question' }).fill('What must we disclose about costs and charges?');
        await page.getByRole('button', { name: 'Ask', exact: true }).click();
        const answer = await asked;
        expect(answer.status()).toBe(403);
        expect(((await answer.json()) as { code: string }).code).toBe('feature_off');
        await expect(page.locator('[data-ask-feature-off]')).toContainText('Ask is switched off for your organisation. Search in the inventory still works.');
      } finally {
        await setOrganisationAi(page, LOGINS.admin, true);
      }
    });

    test('AGT-S7: Research requests ask an agent to check, research or re-tag', async ({ page, apiGuard }) => {
      // AGT-05: an administrator (agents.manage) asks the organisation's own agent to check a
      // source and to research a topic; a library editor asks the library team's agent for a
      // re-tag in the console. Each is a job whose run opens at once. The stand-in runner files
      // no batch, so the re-tag stays "being prepared" here; the batch it files is AGT-S7's
      // integration test. The topic is the attempt's own, so a retry never reads an earlier
      // attempt's request. A request's run must fit under the cap as Run now's does, and the
      // seeded month leaves no room, so the cap is raised first and put back after.
      test.setTimeout(120_000);
      allowStopAfterTheRunEnded(apiGuard);
      const attempt = `${Date.now()}`;
      const topic = `DORA subcontracting ${attempt}`;

      await signInAs(page, LOGINS.admin);
      try {
        await openAgents(page);
        await setCap(page, '40.00');
        const checked = await askOurAgent(page, { source: 'fi.se sweep (E2E)' });
        const researched = await askOurAgent(page, { topic });
        expect([checked.kind, researched.kind]).toEqual(['check_source', 'research_topic']);
        expect(researched.tenantAgentId).toBe(checked.tenantAgentId);
        const ours = page.locator('[data-research-list]');
        await expect(ours.locator(`[data-research-request="${checked.id}"]`)).toContainText('Check this source now');
        await expect(ours.locator(`[data-research-request="${researched.id}"]`)).toContainText(topic);
      } finally {
        await restoreSeededAgent(page);
      }
      await signOut(page);

      await signInAs(page, LOGINS.editor);
      await page.goto('/console/queue');
      const retag = await askForRetag(page, { term: 'Custody', records: `Custody records that hold client money, attempt ${attempt}` });
      expect([retag.kind, retag.tenantAgentId]).toEqual(['retag', null]);
      await expect(page.locator('[data-retag-form]').getByText('Sent. The batch is being prepared.')).toBeVisible();
    });
  });

  test("AGT-S13: A bank cannot switch off, pause or re-scope one of bleqq's agents", async ({ page, apiGuard }) => {
    // AGT-03, AGT-04: an administrator holding agents.manage reads the library team's agents
    // on the agents screen, read-only, with when each runs next and how its last run ended;
    // none is among the organisation's own agents; and the requests the screen never sends
    // answer 403 naming agent_definitions.manage and change nothing. The AI switch line is
    // AGT-S6's here and the integration test's through the worker.
    await signInAs(page, LOGINS.admin);
    await page.goto('/admin/agents');
    await expect(page.getByRole('heading', { level: 1, name: 'Agents' })).toBeVisible();

    const watch = page.locator('[data-platform-watch]');
    const sweeper = watch.locator('[data-platform-agent="watch-sweeper"]');
    await expect(sweeper).toBeVisible();
    await expect(sweeper).toContainText('Weekly');
    // Next run: a date, never "Not scheduled", for a weekly agent.
    await expect(sweeper).toContainText('Next run');
    await expect(sweeper).not.toContainText('Not scheduled');
    // Last run: its state as a pill.
    await expect(sweeper.locator('[data-pill]', { hasText: /^(Done|Running|Failed|Stopped)$/ })).toHaveCount(1);
    // Read-only: nothing of the library's watch can be pressed, and none of it is our own.
    await expect(watch.getByRole('button')).toHaveCount(0);
    const own = page.locator('[data-our-agents]');
    await expect(own.locator(`[data-agent-key="${SEEDED_AGENT}"]`)).toBeVisible();
    await expect(own.locator('[data-agent-key="watch-sweeper"]')).toHaveCount(0);

    // Adding it as our own, changing how it runs, and stopping one of its runs.
    apiGuard.allow(/\/api\/v1\/(agents|agent-definitions\/watch-sweeper\/settings|agent-runs\/[^/]+\/interrupt)$/, 403, "the library team's agents are the platform's: an administrator is refused (agent_definitions.manage)");
    const api = sessionApi(page);
    const before = await answered<{ items: { key: string; cadence: string; jurisdictions: string[] }[] }>(api.get('/agents/platform?limit=100'), 200);
    for (const call of [
      api.post('/agents', { agent: 'watch-sweeper' }),
      api.put('/agent-definitions/watch-sweeper/settings', { cadence: 'monthly', jurisdictions: ['se'], monthlyBudget: '1.00' }),
      api.post(`/agent-runs/${SWEEPER_RUN_ON_V2}/interrupt`, {}),
    ]) {
      const refused = await answered<{ code: string; requiredPermission: string }>(call, 403);
      expect(refused).toMatchObject({ code: 'permission_denied', requiredPermission: 'agent_definitions.manage' });
    }
    // Nothing about it changed.
    const after = await answered<typeof before>(api.get('/agents/platform?limit=100'), 200);
    const pick = (page: typeof before) => page.items.filter((item) => item.key === 'watch-sweeper').map(({ key, cadence, jurisdictions }) => ({ key, cadence, jurisdictions }));
    expect(pick(after)).toEqual(pick(before));
  });

  test('AGT-S10 J-4 @smoke: an agent registers a change and a proposal, an editor approves, the tenant sees what changed', async ({ page, browser, playwright, apiGuard }, testInfo) => {
    // AGT-01, ID-10, WAT-02, PRO-02, INV-04, INV-05: one night of the watch sweeper, from the
    // identity the library team registers to what the organisation's officer reads the next
    // morning. The person who registers the identity (agents.manage and
    // agent_definitions.manage) is not the editor who approves what it files.
    test.setTimeout(180_000);
    allowStepUp(apiGuard, /\/api\/v1\/agent-principals(\/[^/]+\/revoke)?$/);
    allowStepUp(apiGuard, /\/proposals\/.+\/approve$/);

    // The registrar works in a context of their own, so the identity is revoked whatever
    // state the journey's page is left in.
    const admin = await browser.newContext({ baseURL: testInfo.project.use.baseURL });
    const adminPage = await admin.newPage();
    apiGuard.watch(adminPage);
    const identity = { name: `J-4 sweeper ${Date.now()}`, agent: 'watch-sweeper', applicationId: newApplicationId('j4-sweeper'), scopes: J4_SCOPES };
    await signInAs(adminPage, LOGINS.agentsAdmin);
    const identityId = await registerAgentIdentity(adminPage, LOGINS.agentsAdmin, identity);
    // The agent is the API and its own token, nothing else: no session and no cookie.
    let agent: APIRequestContext | undefined;
    try {
      agent = await machineAs(playwright, identity.applicationId);

      // The run opens, then reads the terms it may name (AGT-02).
      const run = await send<{ id: string }>(agent.post('/api/v1/agent-runs', write({ agent: 'watch-sweeper', model: J4_MODEL, pipelineVersion: '0.4' })), 201);
      const regimes = await send<{ items: { id: string; key: string }[] }>(agent.get('/api/v1/taxonomy/terms', { params: { dimension: 'regime' } }), 200);
      const regime = regimes.items.find((term) => term.key === 'securities');
      expect(regime, 'the securities regime is a term the agent can name').toBeDefined();
      // The duty, found the way the sweeper finds one: the nearest library record to the text.
      const similar = await send<{ items: { id: string; type: string; title: string }[] }>(agent.post('/api/v1/search/similar', { data: { text: J4_OBLIGATION_TITLE, types: ['obligation'] } }), 200);
      const duty = similar.items.find((hit) => hit.title === J4_OBLIGATION_TITLE);
      expect(duty, `${J4_OBLIGATION} is in the library`).toBeDefined();
      const obligationId = duty?.id ?? '';

      // Registered with its regime (D-39), linked to the duty as a suggestion. The stable key
      // and the date are the attempt's own, so a retry is a second reform, not a merge: the
      // date is a day later for each version the duty already has.
      const attempt = `${Date.now()}`;
      const { versions: earlier } = await send<{ versions: unknown[] }>(agent.get(`/api/v1/obligations/${obligationId}`), 200);
      const inForce = seededIsoDay(30 + earlier.length);
      const stableKey = `chg-e2e-j4-order-recording-${attempt}`;
      const change = await send<{ id: string }>(
        agent.post(
          '/api/v1/changes',
          write({
            stableKey,
            title: `FI tightens the recording of client order calls (${attempt})`,
            changeType: 'adopted',
            authorityLabel: 'Finansinspektionen',
            authorityCode: 'fi',
            summary: 'FI expects a firm to review its recording policy for client order calls at least once a year.',
            sourceLabel: 'Finansinspektionen',
            sourceUrl: J4_SOURCE,
            documents: [{ url: J4_SOURCE, isPrimary: true }],
            termIds: [regime?.id],
            obligationLinks: [{ obligationId, confidence: 0.86 }],
            agentRunId: run.id,
            model: J4_MODEL,
          }),
        ),
        201,
      );

      // The new version of the duty, filed under the change and the run, a source per field.
      const added = {
        sv: `Från ${inForce} ser företaget över policyn minst en gång om året och dokumenterar resultatet.`,
        en: `From ${inForce}, the firm reviews the policy at least once a year and records the outcome.`,
      };
      const title = `Add a new version of the order recording obligation, with a yearly policy review (${attempt})`;
      const proposal = await send<{ status: string; changeId: string; agentRunId: string; fieldSources: Record<string, string> }>(
        agent.post(
          '/api/v1/proposals',
          write({
            kind: 'new_obligation_version',
            title,
            targetType: 'obligation',
            targetId: obligationId,
            changeId: change.id,
            agentRunId: run.id,
            payload: {
              summaries: { sv: `${J4_SUMMARY.sv} ${added.sv}`, en: `${J4_SUMMARY.en} ${added.en}` },
              originalLanguage: 'sv',
              isMachine: true,
              effectiveFrom: inForce,
              effectiveFromPrecision: 'day',
            },
            fieldSources: { 'summaries.sv': J4_SOURCE, 'summaries.en': J4_SOURCE, effectiveFrom: J4_SOURCE },
            sourceLabel: 'Finansinspektionen, board decision',
            sourceUrl: J4_SOURCE,
            model: J4_MODEL,
          }),
        ),
        201,
      );
      expect(proposal).toMatchObject({ status: 'open', changeId: change.id, agentRunId: run.id, fieldSources: { 'summaries.sv': J4_SOURCE, 'summaries.en': J4_SOURCE, effectiveFrom: J4_SOURCE } });
      const closed = await send<{ status: string }>(
        agent.patch(`/api/v1/agent-runs/${run.id}`, write({ status: 'succeeded', stats: { modelCalls: 2, fetches: 1, sourcesChecked: 0, changesRegistered: 1, proposalsSubmitted: 1 } })),
        200,
      );
      expect(closed.status).toBe('succeeded');

      // A library editor, a different principal from the agent and from its registrar,
      // approves it with a fresh Entra ID sign-in.
      await signInAs(page, LOGINS.editor2);
      await approveQueueProposal(page, LOGINS.editor2, new RegExp(escapeRegExp(title)));
      await signOut(page);

      // The organisation's officer reads the new version on the duty's own card, with what changed.
      await signInAs(page, LOGINS.complianceOfficer);
      // The version this approval produced is the one in force from this attempt's date; the
      // card's own read names its number, and it is the newest the duty has.
      const card = page.waitForResponse((r) => new URL(r.url()).pathname === `/api/v1/obligations/${obligationId}` && r.ok());
      await page.goto(`/inventory/obligations/${obligationId}`);
      const { versions } = (await (await card).json()) as { versions: { versionNumber: number; effectiveFrom: { date: string } | null }[] };
      const produced = versions.find((v) => v.effectiveFrom?.date === inForce)?.versionNumber;
      expect(produced, 'the approval produced a version in force from the proposed date').toBe(Math.max(...versions.map((v) => v.versionNumber)));
      expect(produced).toBeGreaterThan(1);
      await expect(page.locator(`[data-versions-panel] [data-version-row="${produced}"]`)).toBeVisible();
      await page.getByRole('button', { name: 'Show what changed' }).click();
      await expect(page.locator('[data-diff-banner]')).toBeVisible();
      await expect(page.locator('[data-legal-text] ins').filter({ hasText: inForce }).first()).toBeVisible();

      // "Library updates" lists that version under the duty's own title, one tap from the
      // diff; the screen's own read says which row it is.
      const listed = page.waitForResponse((r) => new URL(r.url()).pathname === '/api/v1/library-updates' && r.ok());
      await page.goto('/inventory/updates');
      const { days } = (await (await listed).json()) as { days: { items: { id: string; versionNumber: number | null; target: { id: string } | null }[] }[] };
      const row = days.flatMap((day) => day.items).find((item) => item.target?.id === obligationId && item.versionNumber === produced);
      expect(row, `Library updates lists version ${produced}`).toBeDefined();
      const update = page.locator(`[data-update-id="${row?.id}"]`);
      await expect(update).toBeVisible();
      await expect(update.getByRole('heading', { level: 3 })).toHaveText(J4_OBLIGATION_TITLE);
      await expect(update.getByRole('link', { name: 'Show what changed' })).toHaveAttribute('href', `/inventory/obligations/${obligationId}`);

      // The feed shows the change waiting for triage: the organisation's case opens when the
      // worker delivers the registration (CAS-01), so the feed is read again until it is there.
      await expect(async () => {
        await page.goto('/watch');
        await expect(page.getByRole('tab', { name: /^Needs triage/ })).toHaveAttribute('aria-selected', 'true');
        await page.getByRole('searchbox', { name: 'Search these changes' }).fill(attempt);
        await page.getByRole('button', { name: 'Search' }).click();
        await expect(page.locator(`[data-change="${stableKey}"]`)).toBeVisible({ timeout: 3_000 });
      }).toPass({ timeout: 60_000 });
      await expect(page.locator(`[data-change="${stableKey}"]`).getByText('Needs triage', { exact: true })).toBeVisible();
    } finally {
      // Teardown that runs on failure too: a live identity never outlives the attempt.
      await agent?.dispose();
      await revokeAgentIdentity(adminPage, LOGINS.agentsAdmin, identityId, identity.name);
      await admin.close();
    }
  });

  // --- acc-summary-j11 (ACC-01, ACC-06, ACC-07, J-11) ---------------------------------------
  // The administrator registers the entry and its identity on the admin screens with a fresh
  // Entra ID sign-in; the agent is the API and its own token. Every entry is named for its
  // attempt, so a retry never reads an earlier one's, and every teardown revokes it, on
  // failure too.

  test('ACC-S1: An entry is registered, narrowed to a department, and revoking it stops its credentials', async ({ page, playwright, apiGuard }) => {
    test.setTimeout(120_000);
    allowAccessStepUps(apiGuard);
    await signInAs(page, LOGINS.admin);
    const entryId = await registerEntry(page, LOGINS.admin, { name: `Trading platform coding agent ${Date.now()}`, purpose: J11_PURPOSE, team: J11.team, departments: [J11.department] });
    let agent: APIRequestContext | undefined;
    try {
      // The identity is listed with no last use.
      const applicationId = newApplicationId('acc-s1');
      await registerEntryIdentity(page, LOGINS.admin, entryId, applicationId, ['library:read']);
      const row = page.locator('[data-identities] [data-principals-list] > *').filter({ hasText: applicationId });
      await expect(row.locator('[data-pill]').first()).toHaveText('Never used');
      agent = await machineAs(playwright, applicationId);
      // A duty of the department's products reads; one carrying only the card product
      // type answers 404, the answer a record that does not exist gets.
      expect((await agent.get(`/api/v1/obligations/${J11.tradingObligations[0]}`)).status()).toBe(200);
      const card = await agent.get(`/api/v1/obligations/${J11.cardObligation}`);
      expect(card.status()).toBe(404);
      expect(await card.text()).not.toContain(J11.cardObligation);
      // Revoking the entry stops the identity on its next call, and the security log shows it.
      await revokeEntry(page, LOGINS.admin, entryId);
      expect((await agent.get(`/api/v1/obligations/${J11.tradingObligations[0]}`)).status()).toBe(401);
      await page.goto('/admin/security-log');
      await expect(page.locator('[data-event="principal_revoked"]').first()).toBeVisible();
    } finally {
      await agent?.dispose();
      await revokeEntry(page, LOGINS.admin, entryId);
    }
  });

  test('ACC-S6: A narrowed entry never narrows silently', async ({ page, playwright, apiGuard }) => {
    test.setTimeout(120_000);
    allowAccessStepUps(apiGuard);
    await signInAs(page, LOGINS.admin);
    const name = `Trading platform coding agent ${Date.now()}`;
    const entryId = await registerEntry(page, LOGINS.admin, { name, purpose: J11_PURPOSE, team: J11.team, departments: [J11.department] });
    // Its answer drafts a summary, which adds to the month's spend that AGT-S6 reads.
    await lockAiSwitch();
    let agent: APIRequestContext | undefined;
    try {
      const applicationId = newApplicationId('acc-s6');
      await registerEntryIdentity(page, LOGINS.admin, entryId, applicationId, ['library:read']);
      agent = await machineAs(playwright, applicationId);
      const response = await agent.post('/api/v1/agent-access/what-applies', { data: { description: 'a feature that issues virtual cards against a trading account' } });
      expect(response.status(), await response.text()).toBe(200);
      const body = (await response.json()) as WhatApplies;
      // The answer states the entry, its departments and products and its "as of" date.
      expect(body.scope.narrowed).toBe(true);
      expect(body.scope.entry.name).toBe(name);
      expect(body.scope.departments.map((unit) => unit.name)).toEqual([J11.department]);
      expect(body.scope.asOf).toMatch(/^\d{4}-\d{2}-\d{2}$/);
      // It names card issuing and cards among what it could not see, in the organisation's
      // default language (Swedish here), and says to ask compliance.
      const outside = body.outsideScope.terms.map((row) => `${row.dimension.label}: ${row.term.label}`);
      expect(outside).toContain('Tillståndspliktig verksamhet: Kortutgivning');
      expect(outside).toContain('Produkttyp: Kort');
      expect(body.outsideScope.advice).toBe('ask_compliance');
      // No record carrying those terms appears anywhere in the response.
      expect(await response.text()).not.toContain(J11.cardObligation);
    } finally {
      await agent?.dispose();
      await revokeEntry(page, LOGINS.admin, entryId);
    }
  });

  test("ACC-S13 J-11 @smoke: a bank's coding agent reads what applies to it", async ({ page, browser, playwright, apiGuard }, testInfo) => {
    test.setTimeout(240_000);
    allowAccessStepUps(apiGuard);
    // The second holder of security.manage works in a context of their own (four eyes).
    const security = await browser.newContext({ baseURL: testInfo.project.use.baseURL });
    const securityPage = await security.newPage();
    apiGuard.watch(securityPage);
    await signInAs(page, LOGINS.admin);
    // The administrator registers the Trading team's coding agent, narrowed to Trading's
    // products, and the Entra ID application it reads with, each with a fresh sign-in.
    const entryId = await registerEntry(page, LOGINS.admin, { name: `Trading platform coding agent ${Date.now()}`, purpose: J11_PURPOSE, team: J11.team, departments: [J11.department] });
    let agent: APIRequestContext | undefined;
    // The summary needs the model, so the AI switch stays on while the agent asks (AGT-S6).
    await lockAiSwitch();
    try {
      const applicationId = newApplicationId('acc-s13');
      await registerEntryIdentity(page, LOGINS.admin, entryId, applicationId, ['library:read', 'tenant:read']);
      // Two different people holding security.manage switch reach on, and the administrator
      // enables it on the entry.
      await signInAs(securityPage, LOGINS.securityAdmin);
      await switchTenantReachOn(page, LOGINS.admin, securityPage, LOGINS.securityAdmin);
      await enableEntryReach(page, LOGINS.admin, entryId);

      // The agent asks what applies to a new order-routing service.
      agent = await machineAs(playwright, applicationId);
      const response = await agent.post('/api/v1/agent-access/what-applies', { data: { description: J11_DESCRIPTION } });
      expect(response.status(), await response.text()).toBe(200);
      const body = (await response.json()) as WhatApplies;
      // It receives the organisation's confirmed applicability and reading, with citations.
      expect(body.registerRead).toBe('included');
      for (const stableKey of J11.tradingObligations) {
        const row = body.items.find((item) => item.stableKey === stableKey);
        expect(row, `${stableKey} is on the list`).toBeDefined();
        expect(row?.decision?.applicability).toBe('applies');
        expect(row?.decision?.applicabilityReason).toBeTruthy();
        expect(row?.decision?.interpretation).toBeTruthy();
        expect(row?.instrument.shortName).toBeTruthy();
        expect(row?.refLabel).toBeTruthy();
      }
      // The full list sits beneath a summary labelled as AI-drafted, citing it by stable key.
      expect(body.summary.status).toBe('drafted');
      expect(body.summary.aiGenerated).toBe(true);
      expect(body.summary.notice).toBe("AI-drafted guidance only: your organisation's own confirmed applicability is the decision.");
      expect(body.summary.citations.length).toBeGreaterThan(0);
      for (const cited of body.summary.citations) expect(body.items.map((item) => item.stableKey)).toContain(cited);
      expect(body.total).toBeGreaterThanOrEqual(J11.tradingObligations.length);
      // A line names card issuing as outside its scope, in the organisation's language.
      expect(body.outsideScope.terms.map((row) => row.term.label)).toContain('Kortutgivning');
      expect(body.outsideScope.advice).toBe('ask_compliance');
      expect(await response.text()).not.toContain(J11.cardObligation);

      // A card obligation's stable key answers 404, and a write answers 403.
      expect((await agent.get(`/api/v1/obligations/${J11.cardObligation}`)).status()).toBe(404);
      const write = await agent.post('/api/v1/proposals', { data: {} });
      expect(write.status()).toBe(403);

      // Revoking the entry stops the agent's next call.
      await revokeEntry(page, LOGINS.admin, entryId);
      expect((await agent.post('/api/v1/agent-access/what-applies', { data: { description: J11_DESCRIPTION } })).status()).toBe(401);
    } finally {
      // Teardown, on failure too: the entry revoked, so it reaches nothing, and the
      // organisation's reach off again, as every other journey expects it.
      await agent?.dispose();
      await revokeEntry(page, LOGINS.admin, entryId);
      await switchTenantReachOff(page, LOGINS.admin);
      await security.close();
    }
  });
  // --- end acc-summary-j11 -------------------------------------------------------------------
});
