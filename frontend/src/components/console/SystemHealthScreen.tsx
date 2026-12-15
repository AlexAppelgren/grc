'use client';

import { useState } from 'react';

import { Button } from '@/components/ui/Button';
import { ConfirmDialog } from '@/components/ui/Dialogs';
import { EmptyState } from '@/components/ui/EmptyState';
import { PageHead } from '@/components/ui/PageHead';
import { Pager } from '@/components/ui/Pager';
import { Meta, Panel, Row, Rows } from '@/components/ui/Panel';
import { PillRow } from '@/components/ui/PillRow';
import { QueryState, StatusLine } from '@/components/ui/States';
import { DEAD_EVENTS_PAGE, useDeadEvents, useRetryDeadEvent, useSystemHealth } from '@/features/governance/hooks';
import { isFailing, presentJob, presentQueue } from '@/features/governance/system-health-presentation';
import type { DeadEvent, SystemHealthJob } from '@/features/governance/types';
import { useFormatContext } from '@/features/identity/hooks';
import { useT } from '@/shared/i18n/LocaleProvider';
import { formatDateTime } from '@/shared/utils/format';

// System health (design/screens/console-system-health.html; ADM-02): what the operator reads
// to see that the worker is working. The events waiting for it, each scheduled job's last
// runs, and the events it gave up, any of which can be handed back once the cause is fixed.
// A job and an event are named by their own keys and an error by its type, as the API sends
// them: neither is a phrase, and the API never sends a message or a payload.

function JobRow({ job }: { job: SystemHealthJob }) {
  const t = useT();
  const ctx = useFormatContext();
  return (
    <Row data-job={job.name} data-failing={isFailing(job) ? 'true' : 'false'}>
      <div className="flex flex-wrap items-center gap-2">
        <code className="font-mono font-medium">{job.name}</code>
        <PillRow pills={[presentJob(job, t)]} />
      </div>
      <Meta className="mt-1">
        <span>{t('console.systemHealth.job.lastRun', { when: formatDateTime(job.lastRunAt, ctx) })}</span>
        <span>{job.lastOkAt === null ? t('console.systemHealth.job.neverWorked') : t('console.systemHealth.job.lastWorked', { when: formatDateTime(job.lastOkAt, ctx) })}</span>
        {job.lastErrorAt === null ? null : <span>{t('console.systemHealth.job.lastFailed', { when: formatDateTime(job.lastErrorAt, ctx), error: job.lastError })}</span>}
      </Meta>
    </Row>
  );
}

function DeadEventRow({ event, onRetry }: { event: DeadEvent; onRetry: () => void }) {
  const t = useT();
  const ctx = useFormatContext();
  return (
    <Row className="flex flex-wrap items-center justify-between gap-3" data-dead-event={event.id}>
      <div>
        <code className="font-mono font-medium">{event.topic}</code>
        <Meta className="mt-1">
          <span>{t('console.systemHealth.dead.written', { when: formatDateTime(event.createdAt, ctx) })}</span>
          <span>{t('console.systemHealth.dead.attempts', { count: event.attempts })}</span>
          <span>{t('console.systemHealth.dead.lastError', { error: event.lastError })}</span>
        </Meta>
      </div>
      <Button variant="outline" size="small" onClick={onRetry} aria-label={t('console.systemHealth.dead.retryNamed', { topic: event.topic })}>
        {t('console.systemHealth.dead.retry')}
      </Button>
    </Row>
  );
}

function DeadEvents() {
  const t = useT();
  const [offset, setOffset] = useState(0);
  const events = useDeadEvents(offset);
  const retry = useRetryDeadEvent();
  const [confirming, setConfirming] = useState<DeadEvent | null>(null);
  const [handedBack, setHandedBack] = useState(false);

  return (
    <Panel title={t('console.systemHealth.dead.title')} data-dead-events="">
      {handedBack ? <StatusLine tone="positive">{t('console.systemHealth.dead.handedBack')}</StatusLine> : null}
      <QueryState query={events} rows={2} errorTitle={t('console.systemHealth.dead.errorTitle')}>
        {(data) =>
          data.items.length === 0 ? (
            <EmptyState title={t('console.systemHealth.dead.emptyTitle')} body={t('console.systemHealth.dead.emptyBody')} />
          ) : (
            <>
              <Rows>
                {data.items.map((event) => (
                  <DeadEventRow
                    key={event.id}
                    event={event}
                    onRetry={() => {
                      retry.reset();
                      setHandedBack(false);
                      setConfirming(event);
                    }}
                  />
                ))}
              </Rows>
              {data.total > DEAD_EVENTS_PAGE ? <Pager offset={offset} limit={DEAD_EVENTS_PAGE} shown={data.items.length} total={data.total} onOffset={setOffset} /> : null}
            </>
          )
        }
      </QueryState>
      {confirming === null ? null : (
        <ConfirmDialog
          title={t('console.systemHealth.retry.title')}
          body={t('console.systemHealth.retry.body', { topic: confirming.topic })}
          action={t('console.systemHealth.retry.confirm')}
          busy={retry.isPending}
          error={retry.isError ? retry.error : undefined}
          codes={{ not_found: t('console.systemHealth.retry.gone') }}
          onClose={() => setConfirming(null)}
          onConfirm={() =>
            retry.mutate(confirming.id, {
              onSuccess: () => {
                setConfirming(null);
                setHandedBack(true);
                // The page this event was alone on is gone once it leaves the list.
                setOffset(0);
              },
            })
          }
        />
      )}
    </Panel>
  );
}

export function SystemHealthScreen() {
  const t = useT();
  const ctx = useFormatContext();
  const health = useSystemHealth();

  return (
    <>
      <PageHead title={t('console.systemHealth.title')} lede={t('console.systemHealth.lede')} />
      <QueryState query={health} rows={3} errorTitle={t('console.systemHealth.errorTitle')}>
        {(data) => (
          <>
            <Panel title={t('console.systemHealth.queue.title')} data-queue="">
              <PillRow pills={presentQueue(data, t)} />
              {data.outboxOldestPendingAt === null ? null : (
                <p className="mt-2 text-meta text-muted">{t('console.systemHealth.queue.oldest', { when: formatDateTime(data.outboxOldestPendingAt, ctx) })}</p>
              )}
            </Panel>
            <Panel title={t('console.systemHealth.jobs.title')} data-jobs="">
              {data.jobs.length === 0 ? (
                <EmptyState title={t('console.systemHealth.jobs.emptyTitle')} body={t('console.systemHealth.jobs.emptyBody')} />
              ) : (
                <Rows>
                  {data.jobs.map((job) => (
                    <JobRow key={job.name} job={job} />
                  ))}
                </Rows>
              )}
            </Panel>
          </>
        )}
      </QueryState>
      <DeadEvents />
    </>
  );
}
