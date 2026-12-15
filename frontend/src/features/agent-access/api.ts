import type {
  AccessCallPage,
  AccessEntry,
  AccessEntryInput,
  AccessEntryPage,
  AccessEntryUpdate,
  AccessPrincipalInput,
  TenantReach,
  TenantReachRequest,
} from '@/features/agent-access/types';
import type { Principal } from '@/features/machine-principals/presentation';
import { everyPage } from '@/features/shared/pages';
import { api, segment } from '@/shared/utils/api-client';

// Thin typed wrappers returning `.data` (playbook 6.1) over the agent access
// routes (docs/plans/briefs/AGENT_ACCESS.md) and tenant reach (ACC-08). A write
// the server answers with step_up_required asks the person to sign in again:
// the api client opens the Entra ID window and retries once. `version` goes out
// as If-Match.

const ACCESS = '/api/v1/agent-access';
const REACH = '/api/v1/tenant/reach';

/** The access log's page (design/screens/admin-agent-access.html, "1 to 20 of 146"). */
export const CALLS_PAGE = 20;

const versioned = (version: number) => ({ version });

/** Every entry, revoked ones included: the screen lists them all, so this reads every page. */
export async function listEntries(): Promise<AccessEntryPage> {
  return everyPage(async (page) => (await api.get<AccessEntryPage>(ACCESS, { params: page })).data);
}

export async function getEntry(entryId: string): Promise<AccessEntry> {
  return (await api.get<AccessEntry>(`${ACCESS}/${segment(entryId)}`)).data;
}

export async function registerEntry(body: AccessEntryInput): Promise<AccessEntry> {
  return (await api.post<AccessEntry>(ACCESS, body)).data;
}

export async function updateEntry(entryId: string, version: number, body: AccessEntryUpdate): Promise<AccessEntry> {
  return (await api.patch<AccessEntry>(`${ACCESS}/${segment(entryId)}`, body, versioned(version))).data;
}

export async function revokeEntry(entryId: string, version: number): Promise<AccessEntry> {
  return (await api.post<AccessEntry>(`${ACCESS}/${segment(entryId)}/revoke`, {}, versioned(version))).data;
}

export async function setEntryReach(entryId: string, version: number, enabled: boolean): Promise<AccessEntry> {
  return (await api.put<AccessEntry>(`${ACCESS}/${segment(entryId)}/tenant-reach`, { enabled }, versioned(version))).data;
}

export async function registerPrincipal(entryId: string, body: AccessPrincipalInput): Promise<Principal> {
  return (await api.post<Principal>(`${ACCESS}/${segment(entryId)}/principals`, body)).data;
}

export async function revokePrincipal(entryId: string, principalId: string): Promise<Principal> {
  return (await api.post<Principal>(`${ACCESS}/${segment(entryId)}/principals/${segment(principalId)}/revoke`, {})).data;
}

export async function listCalls(entryId: string, offset: number): Promise<AccessCallPage> {
  return (await api.get<AccessCallPage>(`${ACCESS}/${segment(entryId)}/calls`, { params: { limit: CALLS_PAGE, offset } })).data;
}

export async function getReach(): Promise<TenantReach> {
  return (await api.get<TenantReach>(REACH)).data;
}

export async function requestReach(): Promise<TenantReachRequest> {
  return (await api.post<TenantReachRequest>(`${REACH}/requests`, {})).data;
}

export async function approveReach(request: TenantReachRequest): Promise<TenantReachRequest> {
  return (await api.post<TenantReachRequest>(`${REACH}/requests/${segment(request.id)}/approve`, {}, versioned(request.version))).data;
}

export async function rejectReach(request: TenantReachRequest): Promise<TenantReachRequest> {
  return (await api.post<TenantReachRequest>(`${REACH}/requests/${segment(request.id)}/reject`, {}, versioned(request.version))).data;
}

export async function switchOffReach(): Promise<TenantReach> {
  return (await api.post<TenantReach>(`${REACH}/off`, {})).data;
}
