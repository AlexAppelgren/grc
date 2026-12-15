import type {
  AgentBudget,
  AgentBudgetInput,
  AgentDefinitionDetail,
  AgentDefinitionPage,
  AgentRun,
  AgentRunPage,
  AgentVersion,
  AgentVersionInput,
  PageParams,
  PlatformAgentSettings,
  PlatformAgentSettingsInput,
  PlatformWatchPage,
  ResearchRequest,
  ResearchRequestInput,
  ResearchRequestPage,
  TenantAgent,
  TenantAgentInput,
  TenantAgentPage,
  TenantAgentUpdate,
} from '@/features/agents/types';
import { everyPage } from '@/features/shared/pages';
import { api, segment } from '@/shared/utils/api-client';

// Thin typed wrappers returning `.data` (playbook 6.1) over every operation a
// person's session makes on the agents app. The run writes an agent makes with
// its own key (`startAgentRun`, `finishAgentRun`) are not here: no session can
// make them. Step-up is the api client's: a 403 `step_up_required` runs the
// step-up and retries once, so publishing, retiring and a platform settings
// change need nothing of their own here.

const V1 = '/api/v1';
const DEFINITIONS = `${V1}/agent-definitions`;
const TENANT_AGENTS = `${V1}/agents`;
const RESEARCH = `${V1}/research-requests`;

/** The routes' maximum page, where a screen wants one page to hold everything. */
export const MAX_PAGE = 100;

// ---------------------------------------------------------------------------
// The console: the platform's definitions, versions, settings and runs
// ---------------------------------------------------------------------------

/** Every definition: the list and the pickers show them all, so this reads every page. */
export async function listAgentDefinitions(): Promise<AgentDefinitionPage> {
  return everyPage(async (page) => (await api.get<AgentDefinitionPage>(DEFINITIONS, { params: page })).data);
}

export async function getAgentDefinition(agentKey: string): Promise<AgentDefinitionDetail> {
  return (await api.get<AgentDefinitionDetail>(`${DEFINITIONS}/${segment(agentKey)}`)).data;
}

export async function publishAgentVersion(agentKey: string, body: AgentVersionInput): Promise<AgentVersion> {
  return (await api.post<AgentVersion>(`${DEFINITIONS}/${segment(agentKey)}/versions`, body)).data;
}

export async function retireAgentVersion(agentKey: string, versionNo: number): Promise<AgentVersion> {
  return (await api.post<AgentVersion>(`${DEFINITIONS}/${segment(agentKey)}/versions/${segment(versionNo)}/retire`, {})).data;
}

export async function getPlatformAgentSettings(agentKey: string): Promise<PlatformAgentSettings> {
  return (await api.get<PlatformAgentSettings>(`${DEFINITIONS}/${segment(agentKey)}/settings`)).data;
}

export async function updatePlatformAgentSettings(agentKey: string, body: PlatformAgentSettingsInput): Promise<PlatformAgentSettings> {
  return (await api.put<PlatformAgentSettings>(`${DEFINITIONS}/${segment(agentKey)}/settings`, body)).data;
}

export async function listPlatformRuns(page: PageParams = {}): Promise<AgentRunPage> {
  return (await api.get<AgentRunPage>(`${V1}/console/agent-runs`, { params: page })).data;
}

/** The most pages of the run history one read of an agent's recent runs goes through. */
export const RUN_PAGES_MAX = 5;

export interface RecentPlatformRuns {
  runs: AgentRun[];
  /** True when the read stopped at RUN_PAGES_MAX pages, short of `count`, with history left unread. */
  cutShort: boolean;
}

/**
 * The newest `count` platform runs of one agent. The route takes no agent filter and
 * answers every agent's runs newest first, so one page can hold none of an agent that
 * runs seldom. This reads page after page until it holds `count`, the history ends or
 * RUN_PAGES_MAX pages were read. A bank's run of a definition is that bank's and is
 * left out.
 */
export async function listRecentPlatformRunsOf(agentKey: string, count: number): Promise<RecentPlatformRuns> {
  const runs: AgentRun[] = [];
  for (let page = 0; page < RUN_PAGES_MAX; page += 1) {
    const offset = page * MAX_PAGE;
    const answer = await listPlatformRuns({ limit: MAX_PAGE, offset });
    runs.push(...answer.items.filter((run) => run.agent === agentKey && run.tenantAgentId === null));
    if (runs.length >= count || answer.items.length === 0 || offset + answer.items.length >= answer.total) return { runs: runs.slice(0, count), cutShort: false };
  }
  return { runs, cutShort: true };
}

// ---------------------------------------------------------------------------
// A bank: what bleqq watches, its own agents, their runs, its cap and requests
// ---------------------------------------------------------------------------

export async function listPlatformWatch(page: PageParams = {}): Promise<PlatformWatchPage> {
  return (await api.get<PlatformWatchPage>(`${TENANT_AGENTS}/platform`, { params: page })).data;
}

export async function listTenantAgents(page: PageParams = {}): Promise<TenantAgentPage> {
  return (await api.get<TenantAgentPage>(TENANT_AGENTS, { params: page })).data;
}

export async function createTenantAgent(body: TenantAgentInput): Promise<TenantAgent> {
  return (await api.post<TenantAgent>(TENANT_AGENTS, body)).data;
}

export async function updateTenantAgent(tenantAgentId: string, body: TenantAgentUpdate): Promise<TenantAgent> {
  return (await api.patch<TenantAgent>(`${TENANT_AGENTS}/${segment(tenantAgentId)}`, body)).data;
}

export async function runTenantAgentNow(tenantAgentId: string): Promise<AgentRun> {
  return (await api.post<AgentRun>(`${TENANT_AGENTS}/${segment(tenantAgentId)}/runs`, {})).data;
}

export async function interruptAgentRun(runId: string): Promise<AgentRun> {
  return (await api.post<AgentRun>(`${V1}/agent-runs/${segment(runId)}/interrupt`, {})).data;
}

export async function getAgentBudget(): Promise<AgentBudget> {
  return (await api.get<AgentBudget>(`${V1}/tenant/agent-budget`)).data;
}

export async function putAgentBudget(body: AgentBudgetInput): Promise<AgentBudget> {
  return (await api.put<AgentBudget>(`${V1}/tenant/agent-budget`, body)).data;
}

export async function listResearchRequests(page: PageParams = {}): Promise<ResearchRequestPage> {
  return (await api.get<ResearchRequestPage>(RESEARCH, { params: page })).data;
}

export async function createResearchRequest(body: ResearchRequestInput): Promise<ResearchRequest> {
  return (await api.post<ResearchRequest>(RESEARCH, body)).data;
}
