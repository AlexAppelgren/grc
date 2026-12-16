import { beforeEach, describe, expect, it } from 'vitest';

import { installAdapter, resetApiForTests } from '@/shared/testing/api-adapter';

import { consoleChangeDetailKeys, findConsoleChange } from './change-facts-detail';

// The console has no read of one change, so the page looks its change up in
// the console's list, page after page, and stops as soon as it shows.

const rows = Array.from({ length: 230 }, (_, i) => ({ id: `c${i}` }));

function serve(total = rows.length) {
  return installAdapter((s) => {
    const { limit, offset } = s.params as { limit: number; offset: number };
    return { status: 200, data: { items: rows.slice(0, total).slice(offset, offset + limit), total } };
  });
}

describe('finding one change in the console', () => {
  beforeEach(() => {
    resetApiForTests();
  });

  it('finds a recent change on the first page with one request', async () => {
    const sent = serve();
    expect(await findConsoleChange('c3')).toEqual({ id: 'c3' });
    expect(sent.map((s) => s.params)).toEqual([{ confirmed: 'all', limit: 100, offset: 0 }]);
  });

  it('finds a change past the first page, and reads no page after the one that holds it', async () => {
    const sent = serve();
    expect(await findConsoleChange('c150')).toEqual({ id: 'c150' });
    expect(sent.map((s) => (s.params as { offset: number }).offset)).toEqual([0, 100]);
  });

  it('answers null once the list ends without it, and for an empty list', async () => {
    const sent = serve();
    expect(await findConsoleChange('nowhere')).toBeNull();
    expect(sent.map((s) => (s.params as { offset: number }).offset)).toEqual([0, 100, 200]);
    serve(0);
    expect(await findConsoleChange('c1')).toBeNull();
    expect(consoleChangeDetailKeys.lookup('c1')).toEqual(['console', 'changes', 'lookup', 'c1']);
  });
});
