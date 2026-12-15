import { describe, expect, it } from 'vitest';

import { everyPage, PAGE_MAX } from './pages';

const rows = (from: number, count: number) => Array.from({ length: count }, (_, i) => from + i);

describe('reading every page of a list', () => {
  it('asks once when the first page holds everything', async () => {
    const asked: number[] = [];
    const all = await everyPage(async ({ limit, offset }) => {
      asked.push(offset);
      expect(limit).toBe(PAGE_MAX);
      return { items: rows(0, 3), total: 3 };
    });
    expect(all).toEqual({ items: [0, 1, 2], total: 3 });
    expect(asked).toEqual([0]);
  });

  it('reads the pages past the first and keeps the rows in order', async () => {
    const asked: number[] = [];
    const all = await everyPage(async ({ offset }) => {
      asked.push(offset);
      return { items: rows(offset, Math.min(PAGE_MAX, 230 - offset)), total: 230 };
    });
    expect(asked).toEqual([0, 100, 200]);
    expect(all.items).toHaveLength(230);
    expect(all.items[100]).toBe(100);
    expect(all.items[229]).toBe(229);
    expect(all.total).toBe(230);
  });

  it('fails as a whole when one page fails', async () => {
    await expect(
      everyPage(async ({ offset }) => {
        if (offset === 100) throw new Error('down');
        return { items: rows(offset, 100), total: 150 };
      }),
    ).rejects.toThrow('down');
  });
});
