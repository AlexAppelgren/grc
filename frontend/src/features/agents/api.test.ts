import { beforeEach, describe, expect, it } from 'vitest';

import { installAdapter, resetApiForTests } from '@/shared/testing/api-adapter';

import * as agents from './api';

// Each wrapper hits its route with its method, its body and its query, and
// returns `.data`. The paths are the contract's (backend/apps/agents/api.py).

const scope = { jurisdictions: ['se'], terms: [] };

describe('agents api', () => {
  beforeEach(() => {
    resetApiForTests();
  });

  it('reads and writes the platform definitions, their versions and settings in the console', async () => {
    const sent = installAdapter(() => ({ status: 200, data: { items: [], total: 0 } }));
    expect(await agents.listAgentDefinitions()).toEqual({ items: [], total: 0 });
    await agents.getAgentDefinition('watch-sweeper');
    await agents.publishAgentVersion('watch-sweeper', { versionNo: 4, changeNote: 'Reads the consultation feed.' });
    await agents.retireAgentVersion('watch-sweeper', 2);
    await agents.getPlatformAgentSettings('watch-sweeper');
    await agents.updatePlatformAgentSettings('watch-sweeper', { cadence: 'daily', jurisdictions: ['eu', 'se'], monthlyBudget: '250.00' });

    expect(sent.map((s) => [s.method, s.path])).toEqual([
      ['get', '/api/v1/agent-definitions'],
      ['get', '/api/v1/agent-definitions/watch-sweeper'],
      ['post', '/api/v1/agent-definitions/watch-sweeper/versions'],
      ['post', '/api/v1/agent-definitions/watch-sweeper/versions/2/retire'],
      ['get', '/api/v1/agent-definitions/watch-sweeper/settings'],
      ['put', '/api/v1/agent-definitions/watch-sweeper/settings'],
    ]);
    expect(sent[0]?.params).toEqual({ limit: 100, offset: 0 });
    expect(sent[2]?.body).toEqual({ versionNo: 4, changeNote: 'Reads the consultation feed.' });
    expect(sent[5]?.body).toEqual({ cadence: 'daily', jurisdictions: ['eu', 'se'], monthlyBudget: '250.00' });
  });

  it('puts a key into a path as one segment', async () => {
    const sent = installAdapter(() => ({ status: 200, data: {} }));
    await agents.getAgentDefinition('a/b');
    expect(sent[0]?.path).toBe('/api/v1/agent-definitions/a%2Fb');
  });

  // Review 2026-11-11, defect 2.5: the route answers newest first, so the newest
  // runs are its first page; reading the last page showed the oldest.
  it("reads one agent's newest platform runs from the first page of the newest-first list, without a bank's run", async () => {
    const items = [
      { id: 'r-new', agent: 'watch-sweeper', tenantAgentId: null },
      { id: 'r-bank', agent: 'watch-sweeper', tenantAgentId: 'ta1' },
      { id: 'r-other', agent: 'library-confirmer', tenantAgentId: null },
      { id: 'r-old', agent: 'watch-sweeper', tenantAgentId: null },
    ];
    const sent = installAdapter(() => ({ status: 200, data: { items, total: 4 } }));
    const recent = await agents.listRecentPlatformRunsOf('watch-sweeper', 20);
    expect(recent.runs.map((run) => run.id)).toEqual(['r-new', 'r-old']);
    expect(recent.cutShort).toBe(false);
    expect(sent.map((s) => [s.path, s.params])).toEqual([['/api/v1/console/agent-runs', { limit: 100, offset: 0 }]]);
  });

  it('reads on past the first page for an agent that runs seldom, and stops once it holds enough', async () => {
    const other = Array.from({ length: 100 }, (_, i) => ({ id: `o${i}`, agent: 'library-confirmer', tenantAgentId: null }));
    const sent = installAdapter((s) => {
      const offset = (s.params as { offset: number }).offset;
      return { status: 200, data: { items: offset === 100 ? [{ id: 'r-rare', agent: 'watch-sweeper', tenantAgentId: null }, ...other.slice(1)] : other, total: 1000 } };
    });
    const recent = await agents.listRecentPlatformRunsOf('watch-sweeper', 1);
    expect(recent).toEqual({ runs: [{ id: 'r-rare', agent: 'watch-sweeper', tenantAgentId: null }], cutShort: false });
    expect(sent.map((s) => (s.params as { offset: number }).offset)).toEqual([0, 100]);
  });

  it('stops after a few pages of a long history and says the search was cut short', async () => {
    const other = Array.from({ length: 100 }, (_, i) => ({ id: `o${i}`, agent: 'library-confirmer', tenantAgentId: null }));
    const sent = installAdapter(() => ({ status: 200, data: { items: other, total: 100_000 } }));
    expect(await agents.listRecentPlatformRunsOf('watch-sweeper', 20)).toEqual({ runs: [], cutShort: true });
    expect(sent).toHaveLength(agents.RUN_PAGES_MAX);
  });

  it('reads every page of the definitions', async () => {
    const sent = installAdapter((s) => ({ status: 200, data: { items: [{ key: `a${(s.params as { offset: number }).offset}` }], total: 150 } }));
    expect((await agents.listAgentDefinitions()).items.map((d) => d.key)).toEqual(['a0', 'a100']);
    expect(sent.map((s) => s.params)).toEqual([
      { limit: 100, offset: 0 },
      { limit: 100, offset: 100 },
    ]);
  });

  it("works a bank's own agents, their runs, its cap and its research requests", async () => {
    const sent = installAdapter(() => ({ status: 200, data: {} }));
    await agents.listPlatformWatch({ limit: 20 });
    await agents.listTenantAgents();
    await agents.createTenantAgent({ agent: 'source-checker', cadence: 'weekly', runWeekday: 1, runHour: 6, scope });
    await agents.updateTenantAgent('ta1', { enabled: false });
    await agents.runTenantAgentNow('ta1');
    await agents.interruptAgentRun('r1');
    await agents.getAgentBudget();
    await agents.putAgentBudget({ monthlyCap: '100.00' });
    await agents.listResearchRequests({ offset: 20 });
    await agents.createResearchRequest({ kind: 'research_topic', tenantAgentId: 'ta1', topic: 'Custody', sourceId: null, url: null });

    expect(sent.map((s) => [s.method, s.path])).toEqual([
      ['get', '/api/v1/agents/platform'],
      ['get', '/api/v1/agents'],
      ['post', '/api/v1/agents'],
      ['patch', '/api/v1/agents/ta1'],
      ['post', '/api/v1/agents/ta1/runs'],
      ['post', '/api/v1/agent-runs/r1/interrupt'],
      ['get', '/api/v1/tenant/agent-budget'],
      ['put', '/api/v1/tenant/agent-budget'],
      ['get', '/api/v1/research-requests'],
      ['post', '/api/v1/research-requests'],
    ]);
    expect(sent[0]?.params).toEqual({ limit: 20 });
    expect(sent[2]?.body).toEqual({ agent: 'source-checker', cadence: 'weekly', runWeekday: 1, runHour: 6, scope });
    expect(sent[3]?.body).toEqual({ enabled: false });
    expect(sent[7]?.body).toEqual({ monthlyCap: '100.00' });
    expect(sent[8]?.params).toEqual({ offset: 20 });
    expect(sent[9]?.body).toEqual({ kind: 'research_topic', tenantAgentId: 'ta1', topic: 'Custody', sourceId: null, url: null });
  });

  it('passes a refusal on to the caller as an error', async () => {
    installAdapter(() => ({ status: 403, data: { code: 'permission_denied', detail: 'No.' } }));
    await expect(agents.listAgentDefinitions()).rejects.toThrow();
  });
});
