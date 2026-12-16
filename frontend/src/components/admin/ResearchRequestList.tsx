'use client';

import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';

import { bankAgentKeys, bankAgentName } from '@/components/admin/admin-agents';
import { EmptyState } from '@/components/ui/EmptyState';
import { Pager } from '@/components/ui/Pager';
import { Panel, Row, Rows } from '@/components/ui/Panel';
import { PillRow } from '@/components/ui/PillRow';
import { QueryState } from '@/components/ui/States';
import { presentResearchRequest } from '@/features/agents/agents-presentation';
import { listResearchRequests } from '@/features/agents/api';
import type { ResearchRequest, ResearchRequestState, TenantAgent } from '@/features/agents/types';
import { useFormatContext } from '@/features/identity/hooks';
import type { MessageKey } from '@/shared/i18n';
import { useT } from '@/shared/i18n/LocaleProvider';
import { formatDateTime } from '@/shared/utils/format';

// Our research requests (AGT-05), newest first, twenty a page. While any on the
// page is still queued or running the page is re-read, one request however many
// are open, until every one has settled; the client never works a status out
// for itself.

/** How often the list is re-read while a request is open, in milliseconds (`NEXT_PUBLIC_RESEARCH_POLL_MS`). */
export const RESEARCH_POLL_MS = Number(process.env.NEXT_PUBLIC_RESEARCH_POLL_MS ?? 5000);

/** The list's page (playbook 10's default). */
export const REQUESTS_PAGE = 20;

export function isOpen(status: ResearchRequestState): boolean {
  return status === 'queued' || status === 'running';
}

const KIND_KEY = {
  run_now: 'adminAgents.research.kind.runNow',
  check_source: 'adminAgents.research.kind.checkSource',
  check_url: 'adminAgents.research.kind.checkUrl',
  research_topic: 'adminAgents.research.kind.researchTopic',
  retag: 'adminAgents.research.kind.retag',
  scope_item: 'adminAgents.research.kind.scopeItem',
} as const satisfies Record<ResearchRequest['kind'], MessageKey>;

function RequestRow({ request, agents }: { request: ResearchRequest; agents: readonly TenantAgent[] }) {
  const t = useT();
  const ctx = useFormatContext();
  const agent = agents.find((a) => a.id === request.tenantAgentId);
  const target = request.topic ?? request.url;
  const facts = [
    agent === undefined ? null : bankAgentName(agent.agent, t),
    t('adminAgents.research.by', { name: request.requestedBy.name, date: formatDateTime(request.createdAt, ctx) }),
  ].filter((fact): fact is string => fact !== null);

  return (
    <Row data-research-request={request.id} data-request-status={request.status}>
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="font-semibold">{t(KIND_KEY[request.kind])}</h3>
        <PillRow pills={[presentResearchRequest(request, t)]} />
      </div>
      {target === null ? null : <p className="mt-1 break-words">{target}</p>}
      <p className="mt-1 text-meta text-muted">{facts.join(' · ')}</p>
    </Row>
  );
}

export function ResearchRequestList({ agents }: { agents: readonly TenantAgent[] }) {
  const t = useT();
  const [offset, setOffset] = useState(0);
  const requests = useQuery({
    // Under the list's own key, so a new request re-reads whichever page is open.
    queryKey: [...bankAgentKeys.requests, offset],
    queryFn: () => listResearchRequests({ limit: REQUESTS_PAGE, offset }),
    placeholderData: (previous) => previous,
    refetchInterval: (query) => ((query.state.data?.items ?? []).some((request) => isOpen(request.status)) ? RESEARCH_POLL_MS : false),
  });

  return (
    <Panel title={t('adminAgents.research.listTitle')} data-research-list="">
      <QueryState query={requests} rows={1} errorTitle={t('adminAgents.research.errorTitle')}>
        {(data) =>
          data.items.length === 0 ? (
            <EmptyState title={t('adminAgents.research.emptyTitle')} body={t('adminAgents.research.emptyBody')} />
          ) : (
            <>
              <Rows>
                {data.items.map((request) => (
                  <RequestRow key={request.id} request={request} agents={agents} />
                ))}
              </Rows>
              {data.total > REQUESTS_PAGE ? <Pager inTime offset={offset} limit={REQUESTS_PAGE} shown={data.items.length} total={data.total} onOffset={setOffset} /> : null}
            </>
          )
        }
      </QueryState>
    </Panel>
  );
}
