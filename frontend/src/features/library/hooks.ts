'use client';

import { useMutation, useQueries, useQuery, useQueryClient, type UseMutationResult, type UseQueryResult } from '@tanstack/react-query';

import { vocabularyKeys } from '@/features/vocabularies/hooks';

import * as library from './api';
import type {
  Instrument,
  InstrumentDetail,
  InstrumentPage,
  InstrumentQuery,
  InstrumentSearch,
  LibraryRef,
  Obligation,
  ObligationDetail,
  ObligationQuery,
  Page,
  ProblemReportBody,
  ProblemReportCreated,
  ProvisionNode,
  VersionDiff,
} from './types';

// Query keys for the inventory and the obligation card (playbook 6.1). The
// filters and the date are part of the key, so changing "as of" or asking to
// see outside the footprint re-reads rather than reuses: the version in force
// on a date is a different answer, not a filtered one.

export const libraryKeys = {
  obligations: (query: ObligationQuery, limit: number) => ['library', 'obligations', { ...query, limit }] as const,
  obligation: (obligationId: string, asOf: string) => ['library', 'obligation', obligationId, asOf] as const,
  obligationDiff: (obligationId: string, lang: string) => ['library', 'obligation', obligationId, 'diff', lang] as const,
  instruments: (query: InstrumentQuery, limit: number) => ['library', 'instruments', { ...query, limit }] as const,
  instrument: (instrumentId: string) => ['library', 'instrument', instrumentId] as const,
  provisions: (instrumentId: string, asOf: string) => ['library', 'instrument', instrumentId, 'provisions', asOf] as const,
  provisionDiff: (provisionId: string, lang: string) => ['library', 'provision', provisionId, 'diff', lang] as const,
};

/** Playbook 10: the list default. The head states the total, so a longer library is visibly longer than the page. */
export const OBLIGATION_PAGE = 20;

export function useObligations(query: ObligationQuery, enabled = true): UseQueryResult<Page<Obligation>> {
  return useQuery({
    queryKey: libraryKeys.obligations(query, OBLIGATION_PAGE),
    queryFn: () => library.listObligations({ ...query, limit: OBLIGATION_PAGE, offset: 0 }),
    enabled,
  });
}

/**
 * One obligation as of a date. The date is part of the key, so "as of" is a
 * different answer rather than a filtered one, and an empty date means today
 * in the bank's own time zone, which the server decides.
 */
export function useObligation(obligationId: string, asOf = ''): UseQueryResult<ObligationDetail> {
  return useQuery({
    queryKey: libraryKeys.obligation(obligationId, asOf),
    queryFn: () => library.getObligation(obligationId, asOf),
  });
}

/** "Show what changed", read only once the reader asks for it. */
export function useObligationDiff(obligationId: string, lang: string, enabled: boolean): UseQueryResult<VersionDiff> {
  return useQuery({
    queryKey: libraryKeys.obligationDiff(obligationId, lang),
    queryFn: () => library.getObligationDiff(obligationId, lang),
    enabled,
  });
}

/**
 * Filing a problem report changes no library record and no list this screen
 * reads, so it invalidates nothing: the report lives in the reader's own bank
 * and colleagues there take it up (D-50).
 */
export function useReportObligationProblem(obligationId: string): UseMutationResult<ProblemReportCreated, unknown, ProblemReportBody> {
  return useMutation({ mutationFn: (body) => library.reportProblem('obligation', obligationId, body) });
}

/** One of the bank's tags going on (`on`) or coming off the obligation. */
export interface ObligationTagChange {
  tagKey: string;
  on: boolean;
}

/**
 * Tag or untag the obligation (VOC-08). The answer is the record's tags as they
 * now stand, written into every cached read of this obligation (any "as of":
 * the bank's tags carry no version); the inventory lists re-read, since their
 * rows and the tag filter show the same tags.
 */
export function useChangeObligationTag(obligationId: string): UseMutationResult<LibraryRef[], unknown, ObligationTagChange> {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ tagKey, on }) => (on ? library.tagObligation(obligationId, tagKey) : library.untagObligation(obligationId, tagKey)),
    onSuccess: async (tenantTags) => {
      queryClient.setQueriesData<ObligationDetail>({ queryKey: ['library', 'obligation', obligationId] }, (old) =>
        old !== undefined && 'tenantTags' in old ? { ...old, tenantTags } : old,
      );
      await queryClient.invalidateQueries({ queryKey: ['library', 'obligations'] });
    },
  });
}

/** The bank's own tags, whose usage counts a batch changes. */
const TENANT_TAG = 'tenant_tag';

/** The server's default for BULK_TAGGING_MAX_RECORDS; an operator who changes it there sets the same number here. */
const DEFAULT_BULK_TAGGING_MAX_RECORDS = 200;

/**
 * How many obligations one bulk tagging may name, so the screen refuses a larger
 * selection before it calls. The server keeps its own cap and answers 422
 * `too_many_records` above it whatever this says.
 */
export function bulkTaggingCap(): number {
  const configured = Number(process.env.NEXT_PUBLIC_BULK_TAGGING_MAX_RECORDS);
  return Number.isInteger(configured) && configured > 0 ? configured : DEFAULT_BULK_TAGGING_MAX_RECORDS;
}

/** One tag and the obligations a bulk tagging names. */
export interface ObligationBatch {
  tagKey: string;
  obligationIds: readonly string[];
}

/** VOC-08's preview: a POST that writes nothing, so it is a mutation the screen calls once per Preview, never a cached read. */
export function usePreviewObligationTagging(): UseMutationResult<library.TaggingBatch, unknown, ObligationBatch> {
  return useMutation({ mutationFn: ({ tagKey, obligationIds }) => library.previewObligationTagging(tagKey, obligationIds) });
}

/**
 * VOC-08's commit: one call for the whole batch, never a write per row. The lists and
 * cards re-read, since their rows show the bank's tags, and so do the tag list's usage
 * counts.
 */
export function useTagObligations(): UseMutationResult<library.TaggingBatch, unknown, ObligationBatch> {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ tagKey, obligationIds }) => library.tagObligations(tagKey, obligationIds),
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: ['library', 'obligations'] }),
        queryClient.invalidateQueries({ queryKey: ['library', 'obligation'] }),
        queryClient.invalidateQueries({ queryKey: vocabularyKeys.list(TENANT_TAG) }),
      ]);
    },
  });
}

/** Playbook 10: the inventory's page of regulations, like the obligations list. */
export const INSTRUMENT_PAGE = 20;

/** The route's maximum page: the instrument filter's options, so a picker is not cut at the list's first page. */
export const INSTRUMENT_OPTIONS = 100;

/**
 * A page of regulations (20) and the instrument filter's options (the route's
 * maximum of 100). `enabled` holds back a read only some states need.
 */
export function useInstruments(query: InstrumentQuery, limit: number = INSTRUMENT_PAGE, enabled = true): UseQueryResult<Page<Instrument>> {
  return useQuery({
    queryKey: libraryKeys.instruments(query, limit),
    queryFn: () => library.listInstruments({ ...query, limit, offset: 0 }),
    enabled,
  });
}

export function useInstrument(instrumentId: string): UseQueryResult<InstrumentDetail> {
  return useQuery({
    queryKey: libraryKeys.instrument(instrumentId),
    queryFn: () => library.getInstrument(instrumentId),
  });
}

/** "This looks wrong" on an instrument card, which also reports its provisions; the report stays inside the reader's own bank, so nothing here invalidates. */
export function useReportInstrumentProblem(instrumentId: string): UseMutationResult<ProblemReportCreated, unknown, ProblemReportBody> {
  return useMutation({ mutationFn: (body) => library.reportProblem('instrument', instrumentId, body) });
}

/**
 * The whole provision tree, every version of every unit included, so a
 * reader chooses one by its own chip rather than trusting today's date.
 * `asOf` only decides which version each node's `inForceVersion` names.
 */
export function useInstrumentProvisions(instrumentId: string, asOf = ''): UseQueryResult<ProvisionNode[]> {
  return useQuery({
    queryKey: libraryKeys.provisions(instrumentId, asOf),
    queryFn: () => library.listInstrumentProvisions(instrumentId, asOf),
  });
}

/** "Show what changed" on one provision, read only once the reader asks for it. */
export function useProvisionDiff(provisionId: string, lang: string, enabled: boolean): UseQueryResult<VersionDiff> {
  return useQuery({
    queryKey: libraryKeys.provisionDiff(provisionId, lang),
    queryFn: () => library.getProvisionDiff(provisionId, lang),
    enabled,
  });
}

// ---------------------------------------------------------------------------------------
// The inventory's two lists, paged (INV-01): 20, 50 or 100 rows a page, the route's own
// maximum, or every row at once, read as parallel pages of 100 once the total is known
// (fan out, never chain).
// ---------------------------------------------------------------------------------------
export const PER_PAGE_CHOICES = [20, 50, 100] as const;
export type PerPage = (typeof PER_PAGE_CHOICES)[number] | 'all';
/** The most rows the list routes answer in one read. */
export const LIST_ROUTE_MAX = 100;

export interface PagedList<T> {
  items: T[];
  total: number;
  isPending: boolean;
  isError: boolean;
  /** What failed, for a screen that answers by the problem's code; null when nothing did. */
  error: unknown;
  refetch: () => void;
}

function usePagedList<T, P extends Page<T> = Page<T>>(key: readonly unknown[], read: (limit: number, offset: number) => Promise<P>, perPage: PerPage, page: number): PagedList<T> & { head: P | undefined } {
  const size = perPage === 'all' ? LIST_ROUTE_MAX : perPage;
  const offset = perPage === 'all' ? 0 : page * size;
  // The page in view stays on screen while the next one loads, so paging never flashes empty.
  const filter = JSON.stringify(key);
  const first = useQuery({
    queryKey: [...key, { limit: size, offset }],
    queryFn: () => read(size, offset),
    // Only another page of the same list: rows of another filter are never shown as this one's.
    placeholderData: (previous, previousQuery) => (previousQuery !== undefined && JSON.stringify(previousQuery.queryKey.slice(0, -1)) === filter ? previous : undefined),
  });
  const total = first.data?.total ?? 0;
  const restOffsets = perPage === 'all' && first.data !== undefined ? Array.from({ length: Math.max(Math.ceil(total / size) - 1, 0) }, (_, i) => (i + 1) * size) : [];
  const rest = useQueries({ queries: restOffsets.map((at) => ({ queryKey: [...key, { limit: size, offset: at }], queryFn: () => read(size, at) })) });
  return {
    items: [...(first.data?.items ?? []), ...rest.flatMap((answer) => answer.data?.items ?? [])],
    total,
    head: first.data,
    isPending: first.isPending || rest.some((answer) => answer.isPending),
    isError: first.isError || rest.some((answer) => answer.isError),
    error: first.error ?? rest.find((answer) => answer.isError)?.error ?? null,
    refetch: () => {
      void first.refetch();
      rest.forEach((answer) => void answer.refetch());
    },
  };
}

export function usePagedObligations(query: ObligationQuery, perPage: PerPage, page: number): PagedList<Obligation> {
  return usePagedList(['library', 'obligations', 'paged', query], (limit, offset) => library.listObligations({ ...query, limit, offset }), perPage, page);
}

/**
 * The grouped inventory a page at a time: GET /instruments, or with `search` POST /instruments/search, whose
 * rows carry their matches (INV-S25). A search is never fanned out: every row at once is its one page of 100,
 * so one action runs one search. matchesComplete is null without a search.
 */
export function usePagedRegulations(query: InstrumentQuery, search: InstrumentSearch | null, perPage: PerPage, page: number): PagedList<Instrument> & { matchesComplete: boolean | null } {
  const list = usePagedList<Instrument, InstrumentPage>(
    search === null ? ['library', 'instruments', 'paged', query] : ['library', 'instruments', 'search', search],
    search === null ? (limit, offset) => library.listInstruments({ ...query, limit, offset }) : (limit, offset) => library.searchInstruments({ ...search, limit, offset }),
    search !== null && perPage === 'all' ? LIST_ROUTE_MAX : perPage,
    page,
  );
  return { ...list, matchesComplete: list.head?.matchesComplete ?? null };
}

/** One regulation's obligations the hybrid search finds (INV-S25): its row of POST /instruments/search, read once for the search. */
export function useRegulationMatches(search: InstrumentSearch | null): UseQueryResult<InstrumentPage> {
  return useQuery({
    queryKey: ['library', 'instruments', 'search', search],
    queryFn: () => library.searchInstruments({ ...(search as InstrumentSearch), limit: 1 }),
    enabled: search !== null,
  });
}
