import { describe, expect, it } from 'vitest';

import { createT } from '@/shared/i18n';

import { isFailing, presentJob, presentQueue } from './system-health-presentation';

// System health's pills are computed from the facts the API sends: a count
// waiting, a count given up, and whether a job has worked since it last failed.

const t = createT('en');

describe('system health presentation', () => {
  it('reads an empty queue as good, a count waiting as a count, and anything given up as bad', () => {
    expect(presentQueue({ outboxPending: 0, outboxDead: 0 }, t)).toEqual([{ key: 'waiting', label: 'Nothing waiting', tone: 'positive', order: 0 }]);
    expect(presentQueue({ outboxPending: 1, outboxDead: 0 }, t)).toEqual([{ key: 'waiting', label: '1 event waiting', tone: 'notice', order: 0 }]);
    expect(presentQueue({ outboxPending: 12, outboxDead: 3 }, t)).toEqual([
      { key: 'waiting', label: '12 events waiting', tone: 'notice', order: 0 },
      { key: 'given-up', label: '3 given up', tone: 'negative', order: 1 },
    ]);
    expect(presentQueue({ outboxPending: 0, outboxDead: 1 }, createT('sv')).map((pill) => pill.label)).toEqual(['Inget väntar', '1 uppgiven']);
  });

  it('calls a job failing only while it has not worked since its last failure', () => {
    const never = { lastOkAt: '2026-12-01T08:00:00Z', lastErrorAt: null };
    const recovered = { lastOkAt: '2026-12-01T08:00:00Z', lastErrorAt: '2026-12-01T07:00:00Z' };
    const failing = { lastOkAt: '2026-12-01T06:00:00Z', lastErrorAt: '2026-12-01T07:00:00Z' };
    const neverWorked = { lastOkAt: null, lastErrorAt: '2026-12-01T07:00:00Z' };
    expect([never, recovered, failing, neverWorked].map(isFailing)).toEqual([false, false, true, true]);
    // The API writes instants with and without fractions of a second: they compare as instants, not as text.
    expect(isFailing({ lastOkAt: '2026-12-01T07:00:00.5Z', lastErrorAt: '2026-12-01T07:00:00Z' })).toBe(false);
    expect(presentJob(recovered, t)).toEqual({ key: 'state', label: 'Working', tone: 'positive', order: 0 });
    expect(presentJob(failing, t)).toEqual({ key: 'state', label: 'Failing', tone: 'negative', order: 0 });
  });
});
