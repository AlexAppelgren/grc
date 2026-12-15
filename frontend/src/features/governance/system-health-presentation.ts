import type { PresentedPill } from '@/features/shared/presentation-types';
import type { Translate } from '@/shared/i18n';

import type { SystemHealth, SystemHealthJob } from './types';

// Pills for system health, each computed from the facts the API sends and never chosen by a
// person (design/screens/console-system-health.html). A count is `notice`, as "2 open
// changes" is; nothing waiting is the good end of the scale and an event the worker gave up
// the bad end. A job's state is a severity scale of two: working, or failing.

/** The worker's queue: what waits, then what it gave up. */
export function presentQueue(health: Pick<SystemHealth, 'outboxPending' | 'outboxDead'>, t: Translate): PresentedPill[] {
  const pills: PresentedPill[] = [
    health.outboxPending === 0
      ? { key: 'waiting', label: t('console.systemHealth.queue.none'), tone: 'positive', order: 0 }
      : { key: 'waiting', label: t('console.systemHealth.queue.waiting', { count: health.outboxPending }), tone: 'notice', order: 0 },
  ];
  if (health.outboxDead > 0) pills.push({ key: 'given-up', label: t('console.systemHealth.queue.givenUp', { count: health.outboxDead }), tone: 'negative', order: 1 });
  return pills;
}

/**
 * Whether a job's last run failed: it has failed, and has not worked since. The API keeps
 * the last error after a job recovers, so the two dates decide, never the error alone.
 */
export function isFailing(job: Pick<SystemHealthJob, 'lastOkAt' | 'lastErrorAt'>): boolean {
  if (job.lastErrorAt === null) return false;
  return job.lastOkAt === null || Date.parse(job.lastErrorAt) >= Date.parse(job.lastOkAt);
}

export function presentJob(job: Pick<SystemHealthJob, 'lastOkAt' | 'lastErrorAt'>, t: Translate): PresentedPill {
  return isFailing(job)
    ? { key: 'state', label: t('console.systemHealth.job.failing'), tone: 'negative', order: 0 }
    : { key: 'state', label: t('console.systemHealth.job.working'), tone: 'positive', order: 0 };
}
