// Reading a whole list from a paged route. A screen that needs every row (a picker,
// a short admin list, a find by id) must not stop at the first page: the rows past it
// would be there and never shown.

/** A page as every list route answers it. */
export interface PageOf<T> {
  items: T[];
  total: number;
}

/** The largest page a route answers (API_PAGE_SIZE_MAX). */
export const PAGE_MAX = 100;

/**
 * Every row of a list. The first page names the total and the rest are asked for at
 * once, so a list of one page costs one request.
 */
export async function everyPage<T>(read: (page: { limit: number; offset: number }) => Promise<PageOf<T>>): Promise<PageOf<T>> {
  const first = await read({ limit: PAGE_MAX, offset: 0 });
  const offsets: number[] = [];
  for (let offset = PAGE_MAX; offset < first.total; offset += PAGE_MAX) offsets.push(offset);
  const rest = await Promise.all(offsets.map((offset) => read({ limit: PAGE_MAX, offset })));
  return { items: [first, ...rest].flatMap((page) => page.items), total: first.total };
}
