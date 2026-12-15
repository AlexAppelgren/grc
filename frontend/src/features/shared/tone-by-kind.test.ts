import { describe, expect, it } from 'vitest';

import { pillToneNames } from '@/components/ui/pill-tones';

import { principalStateTone, checkStatusTone, problemReportStatusTone, proposalStatusTone, slotTone } from './tone-by-kind';

// The chunk 5 entries, pinned against design/system/pills-and-labels.md and
// the cards. A tone comes from the row's own kind or from the slot it sits
// in; nothing here may become a choice a person makes.

describe('tone by kind: the watch and console entries', () => {
  it('reads the outcome of a source check off the check, not off its text', () => {
    expect(checkStatusTone.ok).toBe('positive');
    expect(checkStatusTone.failed).toBe('negative');
    // A source nobody has checked yet is a neutral fact, not a failure: the
    // coverage read answers `never` as the third member of the same kind.
    expect(checkStatusTone.never).toBe('information');
    expect(Object.keys(checkStatusTone)).toEqual(['ok', 'failed', 'never']);
  });

  it('reads the state of a machine principal off its own facts', () => {
    expect(principalStateTone).toEqual({ active: 'positive', never_used: 'information', revoked: 'warning' });
  });

  it('gives the watch and console slots the tones the cards draw', () => {
    expect(slotTone.suggested).toBe('information');
    expect(slotTone.confirmed).toBe('positive');
    expect(slotTone.factsToConfirm).toBe('warning');
    expect(slotTone.duplicate).toBe('information');
    expect(slotTone.agentVersion).toBe('brand');
    expect(slotTone.apiScope).toBe('information');
    expect(slotTone.sourceKind).toBe('information');
    expect(slotTone.paused).toBe('information');
    expect(slotTone.stale).toBe('warning');
  });

  it('gives the queue kind pill the change-type slot: notice, chosen by where it sits', () => {
    expect(slotTone.proposalKind).toBe('notice');
  });

  it('reads a proposal\'s status off its own fixed kind: waiting needs attention, approved is good, a decision stands as a neutral fact', () => {
    expect(proposalStatusTone.open).toBe('warning');
    expect(proposalStatusTone.approved).toBe('positive');
    expect(proposalStatusTone.rejected).toBe('information');
    expect(proposalStatusTone.superseded).toBe('information');
  });

  it('takes every tone from the six, so no seventh can be introduced here', () => {
    const tones = [...Object.values(checkStatusTone), ...Object.values(principalStateTone), ...Object.values(slotTone), ...Object.values(proposalStatusTone)];
    for (const tone of tones) expect(pillToneNames).toContain(tone);
  });
});

describe('tone by kind: a problem report', () => {
  it('reads a report waiting for a colleague as warning, a fix as positive, and a decision as information', () => {
    expect(problemReportStatusTone).toEqual({ open: 'warning', answered: 'information', fixed: 'positive', rejected: 'information' });
  });
});
