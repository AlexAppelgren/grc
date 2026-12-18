'use client';

import Link from 'next/link';
import { usePathname, useRouter, useSearchParams } from 'next/navigation';
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';

import {
  APPLICABILITY_VALUES,
  GroupControl,
  InventoryFilterBar,
  REGIME,
  SCOPE_VALUES,
  SERVICE,
  ScopeControl,
  TENANT_TAG,
  type InventoryFilters,
  type InventoryGroup,
  type OverlayFilters,
} from '@/components/inventory/InventoryFilters';
import { InstrumentRow, type RegulationRows, type RegulationSearch } from '@/components/inventory/InstrumentRow';
import { ListPager } from '@/components/inventory/ListPager';
import { ObligationRow, type RowSelection } from '@/components/inventory/ObligationRow';
import { SearchHitRow } from '@/components/inventory/SearchHitRow';
import { NavIcon } from '@/components/shell/NavIcon';
import { Button, ButtonBar } from '@/components/ui/Button';
import { EmptyState } from '@/components/ui/EmptyState';
import { Modal } from '@/components/ui/Modal';
import { Notice } from '@/components/ui/Notice';
import { PageHead } from '@/components/ui/PageHead';
import { Pill } from '@/components/ui/Pill';
import { ErrorState, LoadingState, ProblemAlert, StatusLine } from '@/components/ui/States';
import { VocabularyPicker } from '@/components/vocabularies/VocabularyPicker';
import { useFormatContext } from '@/features/identity/hooks';
import type { TaggingBatch } from '@/features/library/api';
import { bulkTaggingCap, LIST_ROUTE_MAX, usePagedObligations, usePagedRegulations, usePreviewObligationTagging, useTagObligations, type PerPage } from '@/features/library/hooks';
import type { Instrument, InstrumentQuery, InstrumentSearch, Obligation, ObligationQuery, ScopeFilter } from '@/features/library/types';
import { useSearchResults } from '@/features/search/hooks';
import type { SearchRequestBody } from '@/features/search/types';
import { useVocabularyValues } from '@/features/vocabularies/hooks';
import { presentVocabularyValue } from '@/features/vocabularies/vocabulary-presentation';
import { useT } from '@/shared/i18n/LocaleProvider';
import { findDestination, unlocks } from '@/shared/navigation/registry';
import { usePermissions } from '@/shared/navigation/require-permission';
import { formatDate } from '@/shared/utils/format';
import { problemFrom } from '@/shared/utils/problem';

// /inventory (design/screens/tenant-inventory.html; INV-01, INV-03, INV-04,
// FP-03, SRC-01, SRC-02, J-6, D-104, INV-S24). The filters live in the URL as keys and
// a plain date, so a view is linkable and "as of" is never today by accident.
//
// One view, grouped by regulation by default: a page of regulations, each with its
// counts and opening in place to its obligations, or, with Group by None (`group=none`),
// the obligations as one list a page at a time. Every filter works in both: the
// regulation's own (scope, country, regime, instrument) choose the regulations, the
// filters only an obligation has keep the regulations with an obligation they let
// through and narrow the rows under each, and "as of" dates the obligation rows. A link
// to the old Regulations tab (`tab=instruments`) opens the grouped view.
//
// The search bar is the product's search (D-104): as one list, it runs the hybrid search
// over obligations and provisions inside the scope and every filter that is set; grouped,
// it finds regulations by reference or name and, for a holder of search.use, by the same
// hybrid search over their obligations, in one read of POST /instruments/search (INV-S25),
// whose body keeps the phrase out of every address and so out of the request logs. A
// regulation found only through its obligations opens to its matches, best first; one found
// by its name starts closed, its matches one click away; a count says "at least" when the
// search may have left a match out. What is typed is the bank's own words, so it never
// reaches the address bar: it lives in component state and in this tab's history entry,
// where Back from a regulation's page finds it again; Enter runs it. The link to a
// regulation's page carries it after #, which that page reads once and clears.
//
// The one write is bulk tagging (VOC-08, blocks 1 to 12 of the card): a holder
// of vocab.manage selects obligation rows in view, in either grouping, picks one of the
// bank's tags, sees the server's preview and commits the ids that preview showed, as one
// call the server audits once. The selection holds while a filter changes, but only rows
// still in view count, and it clears when the grouping changes, so Tag never acts on a
// row the person is no longer looking at.
//
// The bank's register overlay (REG-01, REG-02) and "Our tags" are filters in the
// same sheet: whether it applies, how the bank stands, the first-line owner and
// the owning team, each a key (a member's id for the owner) in the URL like the rest.

/**
 * The inventory's filters plus the obligations' own: the countries, any number of
 * jurisdiction keys, "Our tags", one of the bank's tag keys, and the register overlay's;
 * each empty or absent means not filtered.
 */
export type ScreenFilters = InventoryFilters & { jurisdiction?: string[]; tenantTag?: string } & Partial<OverlayFilters>;

/** The overlay filters in the order the URL carries them. */
const OVERLAY_KEYS = ['applicability', 'complianceStatus', 'owner', 'ownerTeam'] as const;

const VOCAB_MANAGE = 'vocab.manage';

/** The URL's grouping; anything but "none" reads as the default, by regulation. */
export function groupFrom(params: { get(name: string): string | null }): InventoryGroup {
  return params.get('group') === 'none' ? 'none' : 'regulation';
}

/** The URL's scope; anything but one of the three values reads as the default, "My scope". */
function scopeFrom(value: string | null): ScopeFilter {
  return SCOPE_VALUES.find((scope) => scope === value) ?? 'in';
}

/** The URL's filters. Unknown or missing parameters read as "not filtered". */
export function filtersFrom(params: { get(name: string): string | null; getAll(name: string): string[] }): ScreenFilters {
  return {
    instrument: params.get('instrument') ?? '',
    regime: params.get('regime') ?? '',
    service: params.get('service') ?? '',
    dutyType: params.get('dutyType') ?? '',
    asOf: params.get('asOf') ?? '',
    scope: scopeFrom(params.get('scope')),
    // Repeated, `jurisdiction=se&jurisdiction=no`, as the route reads it.
    jurisdiction: params.getAll('jurisdiction').filter((key) => key !== ''),
    tenantTag: params.get('tenantTag') ?? '',
    applicability: APPLICABILITY_VALUES.find((value) => value === params.get('applicability')) ?? '',
    complianceStatus: params.get('complianceStatus') ?? '',
    owner: params.get('owner') ?? '',
    ownerTeam: params.get('ownerTeam') ?? '',
  };
}

/** The grouping and the filters back into a query string: keys only, and nothing for what is the default. */
export function searchOf(group: InventoryGroup, filters: ScreenFilters): string {
  const search = new URLSearchParams();
  if (group === 'none') search.set('group', 'none');
  if (filters.instrument !== '') search.set('instrument', filters.instrument);
  if (filters.regime !== '') search.set('regime', filters.regime);
  if (filters.service !== '') search.set('service', filters.service);
  if (filters.dutyType !== '') search.set('dutyType', filters.dutyType);
  if (filters.asOf !== '') search.set('asOf', filters.asOf);
  if (filters.scope !== 'in') search.set('scope', filters.scope);
  for (const key of filters.jurisdiction ?? []) search.append('jurisdiction', key);
  if (filters.tenantTag !== undefined && filters.tenantTag !== '') search.set('tenantTag', filters.tenantTag);
  for (const key of OVERLAY_KEYS) {
    const value = filters[key];
    if (value !== undefined && value !== '') search.set(key, value);
  }
  return search.toString();
}

/** A scope filter as the routes read it: a `dimension:key` term. */
function termsOf(filters: InventoryFilters): string[] {
  return [...(filters.regime === '' ? [] : [`${REGIME}:${filters.regime}`]), ...(filters.service === '' ? [] : [`${SERVICE}:${filters.service}`])];
}

/** The obligation filters both reads share: duty type, our tags and the register overlay. */
function obligationOnly(filters: ScreenFilters): ObligationQuery & InstrumentQuery {
  const query: ObligationQuery & InstrumentQuery = {};
  if (filters.dutyType !== '') query.dutyType = filters.dutyType;
  if (filters.tenantTag !== undefined && filters.tenantTag !== '') query.tenantTag = [filters.tenantTag];
  if (filters.applicability !== undefined && filters.applicability !== '') query.applicability = filters.applicability;
  if (filters.complianceStatus !== undefined && filters.complianceStatus !== '') query.complianceStatus = filters.complianceStatus;
  if (filters.owner !== undefined && filters.owner !== '') query.owner = filters.owner;
  if (filters.ownerTeam !== undefined && filters.ownerTeam !== '') query.ownerTeam = filters.ownerTeam;
  return query;
}

/** The obligations read's query. */
export function queryOf(filters: ScreenFilters): ObligationQuery {
  const term = termsOf(filters);
  const query: ObligationQuery = obligationOnly(filters);
  if (filters.instrument !== '') query.instrument = filters.instrument;
  if (term.length > 0) query.term = term;
  if ((filters.jurisdiction ?? []).length > 0) query.jurisdiction = filters.jurisdiction;
  if (filters.asOf !== '') query.asOf = filters.asOf;
  if (filters.scope !== 'in') query.footprint = filters.scope;
  return query;
}

/**
 * The obligations under one opened regulation: the list's query without the regime, which
 * chose the regulation already, so the rows are the ones its count counted. The row adds
 * its own instrument.
 */
export function groupedQueryOf(filters: ScreenFilters): ObligationQuery {
  return queryOf({ ...filters, regime: '', instrument: '' });
}

/** The search the bar runs: the list's own filters and scope, over obligations and provisions only. */
export function searchRequestOf(filters: InventoryFilters & { jurisdiction?: string[] }, q: string): SearchRequestBody {
  const term = termsOf(filters);
  const countries = filters.jurisdiction ?? [];
  const body: SearchRequestBody = {
    q,
    limit: 20,
    types: ['obligation', 'provision'],
    filters: {
      footprint: filters.scope,
      ...(filters.instrument === '' ? {} : { instrument: filters.instrument }),
      ...(term.length === 0 ? {} : { term }),
      ...(filters.dutyType === '' ? {} : { dutyType: filters.dutyType }),
      ...(countries.length === 0 ? {} : { jurisdiction: countries }),
    },
  };
  if (filters.asOf !== '') body.asOf = filters.asOf;
  return body;
}

/**
 * The regulations read's query: the regulation's own filters (instrument, regime, countries,
 * scope and the phrase, matched against names) and the filters only an obligation has, which
 * keep the regulations with an obligation they let through. Service is a term on the obligation.
 */
export function instrumentQueryOf(filters: ScreenFilters, q = ''): InstrumentQuery {
  const query: InstrumentQuery = obligationOnly(filters);
  if (filters.instrument !== '') query.instrument = filters.instrument;
  if (filters.regime !== '') query.regime = filters.regime;
  if (filters.service !== '') query.term = [`${SERVICE}:${filters.service}`];
  if (q !== '') query.q = q;
  if ((filters.jurisdiction ?? []).length > 0) query.jurisdiction = filters.jurisdiction;
  if (filters.scope !== 'in') query.footprint = filters.scope;
  return query;
}

/** The same read with the phrase also searched among the obligations, as of the date in view: the body of POST /instruments/search. */
export function instrumentSearchOf(filters: ScreenFilters, q: string): InstrumentSearch {
  const { footprint, ...query } = instrumentQueryOf(filters, q);
  return { ...query, q, footprint: footprint ?? 'in', ...(filters.asOf === '' ? {} : { asOf: filters.asOf }) };
}

/** The longest phrase the inventory's search takes, as POST /instruments/search reads it. */
export const SEARCH_MAX_CHARS = 200;

/**
 * Whether a filter is set that a regulation's page cannot keep: the obligations' own, but for
 * the answer, which it keeps in the bank's scope. The regulation's own filters chose it already.
 */
export function beyondThePage(filters: ScreenFilters): boolean {
  return (
    filters.dutyType !== '' ||
    filters.service !== '' ||
    (filters.tenantTag ?? '') !== '' ||
    (filters.complianceStatus ?? '') !== '' ||
    (filters.owner ?? '') !== '' ||
    (filters.ownerTeam ?? '') !== '' ||
    (filters.scope !== 'in' && (filters.applicability ?? '') !== '')
  );
}

/** Whether the reader narrowed the list, which decides which empty state answers them. */
export function isNarrowed(filters: ScreenFilters): boolean {
  return (
    filters.instrument !== '' ||
    filters.regime !== '' ||
    filters.service !== '' ||
    filters.dutyType !== '' ||
    filters.asOf !== '' ||
    (filters.jurisdiction ?? []).length > 0 ||
    (filters.tenantTag ?? '') !== '' ||
    OVERLAY_KEYS.some((key) => (filters[key] ?? '') !== '')
  );
}

/** The ids of the selection that are on the page now: the only ones Tag may name. */
export function selectedInView(selected: ReadonlySet<string>, items: readonly Obligation[]): Obligation[] {
  return items.filter((obligation) => selected.has(obligation.id));
}

/** The select-all for the page: checked when every row is, mixed when some are. */
function SelectAll({ count, selectedCount, onChange }: { count: number; selectedCount: number; onChange: (checked: boolean) => void }) {
  const t = useT();
  const box = useRef<HTMLInputElement>(null);
  const mixed = selectedCount > 0 && selectedCount < count;
  useEffect(() => {
    if (box.current !== null) box.current.indeterminate = mixed;
  }, [mixed]);
  return (
    <label className="mb-2.5 ml-4 flex items-center gap-2.5 font-semibold">
      <input ref={box} type="checkbox" className="size-5 accent-button" checked={count > 0 && selectedCount === count} onChange={(event) => onChange(event.target.checked)} data-select-all="" />
      {t('inventory.bulk.selectAll', { count })}
    </label>
  );
}

/** The refusals said in the dialog's own words; anything else offers Try again. */
const KNOWN_REFUSALS: ReadonlySet<string> = new Set(['too_many_records', 'unknown_key', 'permission_denied']);

/**
 * Tag, then Preview, then the commit. The preview and the commit are two calls, and
 * the commit names the ids the preview showed (would gain, already carry), not the
 * selection as it may since have become. Every count is the server's.
 */
function BulkTagDialog({ rows, onClose, onDone }: { rows: readonly Obligation[]; onClose: () => void; onDone: (result: TaggingBatch) => void }) {
  const t = useT();
  const [tagKey, setTagKey] = useState('');
  const values = useVocabularyValues(TENANT_TAG);
  const preview = usePreviewObligationTagging();
  const commit = useTagObligations();
  const shown = preview.data;
  const titles = new Map(rows.map((row) => [row.id, row.title === null ? row.refLabel : row.title.text]));
  const tagLabel = shown?.tag.label ?? values.data?.find((row) => row.key === tagKey)?.label ?? tagKey;
  const failed = commit.isError ? commit : preview.isError ? preview : null;

  let title = t('inventory.bulk.chooseTitle', { count: rows.length });
  if (shown !== undefined) title = shown.gained.count === 0 ? t('inventory.bulk.nothingTitle') : t('inventory.bulk.previewTitle', { tag: shown.tag.label, count: rows.length });

  const back = () => {
    preview.reset();
    commit.reset();
  };
  const run = () => {
    if (tagKey === '') return;
    commit.reset();
    preview.mutate({ tagKey, obligationIds: rows.map((row) => row.id) });
  };
  const send = () => {
    if (shown === undefined) return;
    commit.mutate({ tagKey: shown.tag.key, obligationIds: [...shown.gained.ids, ...shown.alreadyTagged.ids] }, { onSuccess: onDone });
  };
  const tagPill = shown === undefined ? null : presentVocabularyValue(TENANT_TAG, { key: shown.tag.key, kind: shown.tag.kind, label: shown.tag.label, extra: {} });

  return (
    <Modal open onOpenChange={(open) => (open ? undefined : onClose())} title={title}>
      <div data-bulk-tag="" aria-busy={preview.isPending || commit.isPending}>
        {shown === undefined ? (
          <>
            <VocabularyPicker list={TENANT_TAG} tier="tenant" label={t('inventory.bulk.tagField')} value={tagKey === '' ? [] : [tagKey]} onChange={(keys) => setTagKey(keys[keys.length - 1] ?? '')} />
            <p className="mt-1.5 text-meta text-muted">{t('inventory.bulk.chooseHint')}</p>
            {preview.isPending ? <LoadingState rows={1} /> : null}
          </>
        ) : (
          <>
            <dl className="m-0 mb-3.5 grid grid-cols-3 gap-2.5" data-bulk-counts="">
              {[
                ['gained', shown.gained.count, t('inventory.bulk.wouldGain')] as const,
                ['already', shown.alreadyTagged.count, t('inventory.bulk.alreadyCarry')] as const,
                ['skipped', shown.skipped.count, t('inventory.bulk.skipped')] as const,
              ].map(([key, count, label]) => (
                <div key={key} className="rounded-card border border-line p-3" data-bulk-count={key}>
                  <dd className="m-0 text-title font-semibold">{count}</dd>
                  <dt className="text-meta text-muted">{label}</dt>
                </div>
              ))}
            </dl>
            {shown.gained.count === 0 && shown.skipped.count === 0 ? (
              <p className="text-meta text-muted">{t('inventory.bulk.allCarry', { count: shown.alreadyTagged.count, tag: shown.tag.label })}</p>
            ) : null}
            <ul className="m-0 grid list-none gap-2 p-0" data-bulk-preview="">
              {shown.gained.ids.map((id) => (
                <li key={id} data-bulk-preview-row="gains" data-obligation-id={id}>
                  <span className="block">{titles.get(id) ?? id}</span>
                  <span className="text-meta text-muted">{t('inventory.bulk.wouldGain')}</span>
                </li>
              ))}
              {shown.alreadyTagged.ids.map((id) => (
                <li key={id} data-bulk-preview-row="carries" data-obligation-id={id}>
                  <span className="block">{titles.get(id) ?? id}</span>
                  <span className="flex items-center gap-1.5 text-meta text-muted">
                    {tagPill === null ? null : (
                      <Pill tone={tagPill.tone} outlined={tagPill.outlined}>
                        {tagPill.label}
                      </Pill>
                    )}
                    {t('inventory.bulk.alreadyCarries')}
                  </span>
                </li>
              ))}
            </ul>
            {shown.skipped.count > 0 ? <p className="mt-2.5 text-meta text-muted">{t('inventory.bulk.skippedNote', { count: shown.skipped.count })}</p> : null}
            {shown.gained.count > 0 ? <p className="mt-2.5 text-meta text-muted">{t('inventory.bulk.auditNote')}</p> : null}
          </>
        )}

        {failed === null ? null : KNOWN_REFUSALS.has(problemFrom(failed.error)?.code ?? '') ? (
          <ProblemAlert
            error={failed.error}
            codes={{ too_many_records: t('inventory.bulk.tooMany'), unknown_key: t('inventory.bulk.retired', { tag: tagLabel }), permission_denied: t('inventory.bulk.denied') }}
          />
        ) : (
          <div role="alert" className="mt-2.5 flex flex-wrap items-center gap-2" data-bulk-tag-failed="">
            <span className="text-meta text-negative">{t('inventory.bulk.failed')}</span>
            <Button variant="outline" size="small" onClick={failed === commit ? send : run}>
              {t('common.tryAgain')}
            </Button>
          </div>
        )}

        <ButtonBar className="mt-4">
          {shown === undefined ? (
            <>
              <Button variant="ghost" onClick={onClose}>
                {t('common.cancel')}
              </Button>
              <Button onClick={run} disabled={tagKey === '' || preview.isPending}>
                {t('inventory.bulk.preview')}
              </Button>
            </>
          ) : shown.gained.count === 0 ? (
            <Button onClick={onClose}>{t('common.close')}</Button>
          ) : (
            <>
              <Button variant="ghost" onClick={back} disabled={commit.isPending}>
                {t('common.back')}
              </Button>
              <Button onClick={send} disabled={commit.isPending}>
                {t('inventory.bulk.commit', { count: shown.gained.count })}
              </Button>
            </>
          )}
        </ButtonBar>
      </div>
    </Modal>
  );
}

/** The search bar (foundations.md "Search field"): Enter runs it, Clear returns the list. */
function SearchBar({ draft, placeholder, onDraft, onRun, onClear }: { draft: string; placeholder: string; onDraft: (next: string) => void; onRun: () => void; onClear: () => void }) {
  const t = useT();
  return (
    <form
      role="search"
      className="flex h-9 max-w-[560px] min-w-0 flex-[1_1_320px] items-center gap-2 rounded-control border border-line-strong bg-surface pr-1 pl-2.5 text-muted focus-within:outline-2 focus-within:outline-offset-2 focus-within:outline-focus max-lg:max-w-none pointer-coarse:h-11"
      onSubmit={(event) => {
        event.preventDefault();
        onRun();
      }}
    >
      <NavIcon id="search" />
      <input
        type="search"
        aria-label={t('inventory.search.label')}
        placeholder={placeholder}
        value={draft}
        onChange={(event) => onDraft(event.target.value)}
        className="h-full min-w-0 flex-1 bg-transparent text-body text-fg outline-none placeholder:text-muted placeholder:italic [&::-webkit-search-cancel-button]:appearance-none"
      />
      {draft === '' ? null : (
        <button type="button" aria-label={t('inventory.search.clear')} onClick={onClear} className="inline-flex size-7 items-center justify-center rounded-control text-muted hover:text-fg">
          <NavIcon id="close" />
        </button>
      )}
    </form>
  );
}

/**
 * The selection of obligation rows and the tagging it leads to, over the rows in view.
 * Each grouping keeps its own, so changing the grouping starts with nothing selected.
 */
function useBulkTagging(items: readonly Obligation[]) {
  const permissions = usePermissions();
  const manages = permissions?.includes(VOCAB_MANAGE) === true;
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const [tagging, setTagging] = useState(false);
  const [done, setDone] = useState<TaggingBatch | null>(null);
  const inView = selectedInView(selected, items);
  const toggle = (id: string, checked: boolean) => {
    const next = new Set(selected);
    if (checked) next.add(id);
    else next.delete(id);
    setSelected(next);
  };
  return {
    manages,
    inView,
    done,
    tagging,
    selectionFor: (obligation: Obligation): RowSelection | undefined =>
      manages ? { checked: selected.has(obligation.id), onChange: (checked) => toggle(obligation.id, checked) } : undefined,
    selectAll: manages && items.length > 0 ? <SelectAll count={items.length} selectedCount={inView.length} onChange={(checked) => setSelected(checked ? new Set(items.map((row) => row.id)) : new Set())} /> : null,
    clear: () => setSelected(new Set()),
    open: () => {
      setDone(null);
      setTagging(true);
    },
    close: () => setTagging(false),
    finish: (result: TaggingBatch) => {
      setTagging(false);
      setSelected(new Set());
      setDone(result);
    },
  };
}

/** What was tagged last, the selection's bar with Tag, and the dialog Tag opens. */
function BulkTagging({ bulk, hidden = false }: { bulk: ReturnType<typeof useBulkTagging>; hidden?: boolean }) {
  const t = useT();
  const cap = bulkTaggingCap();
  const overCap = bulk.inView.length > cap;
  const openTag = () => {
    // Refused here, before any call, above the cap; the server refuses the same.
    if (overCap || bulk.inView.length === 0) return;
    bulk.open();
  };
  return (
    <>
      {bulk.done === null ? null : (
        <div className="mb-3" data-bulk-tag-done="">
          <StatusLine tone="positive">
            {bulk.done.alreadyTagged.count > 0
              ? `${t('inventory.bulk.done', { tag: bulk.done.tag.label, count: bulk.done.gained.count })} ${t('inventory.bulk.doneAlready', { count: bulk.done.alreadyTagged.count })}`
              : t('inventory.bulk.done', { tag: bulk.done.tag.label, count: bulk.done.gained.count })}
          </StatusLine>
        </div>
      )}

      {bulk.manages && !hidden && bulk.inView.length > 0 ? (
        <div role="region" aria-label={t('inventory.bulk.selection')} className="mb-3 flex flex-wrap items-center justify-between gap-3 rounded-card border border-fg bg-surface px-3.5 py-2.5" data-bulk-selection="">
          <b>{t('inventory.bulk.selected', { count: bulk.inView.length })}</b>
          <ButtonBar className="mt-0">
            <Button variant="ghost" size="small" onClick={bulk.clear}>
              {t('inventory.bulk.clear')}
            </Button>
            <Button size="small" onClick={openTag} disabled={overCap} aria-describedby={overCap ? 'bulk-tag-cap' : undefined}>
              {t('inventory.bulk.tag')}
            </Button>
          </ButtonBar>
          {overCap ? (
            <p id="bulk-tag-cap" className="w-full text-meta text-negative">
              {t('inventory.bulk.overCap', { cap })}
            </p>
          ) : null}
        </div>
      ) : null}

      {bulk.tagging ? <BulkTagDialog rows={bulk.inView} onClose={bulk.close} onDone={bulk.finish} /> : null}
    </>
  );
}

/**
 * The page and page size of a list, back to the first page whenever what it lists changes.
 * Without `everyRow` (a search, one read per action) every row at once is not offered, and a
 * choice of it reads as the route's largest page.
 */
function usePaging(listKey: string, everyRow = true) {
  const [chosen, setPerPage] = useState<PerPage>(20);
  const perPage = everyRow || chosen !== 'all' ? chosen : LIST_ROUTE_MAX;
  const [page, setPage] = useState(0);
  const [pagedFor, setPagedFor] = useState(listKey);
  if (pagedFor !== listKey) {
    // A new filter or search starts again at the first page.
    setPagedFor(listKey);
    setPage(0);
  }
  return {
    perPage,
    page,
    pager: (total: number, shown: number) => (
      <ListPager
        total={total}
        shown={shown}
        perPage={perPage}
        page={page}
        everyRow={everyRow}
        onPage={setPage}
        onPerPage={(next) => {
          setPerPage(next);
          setPage(0);
        }}
      />
    ),
  };
}

/** The empty answer of either grouping: the scope's, our tag's, the filters', or the library's. */
function emptyOf(filters: ScreenFilters, pathname: string, group: InventoryGroup, scopeAction: { label: string; href: string } | undefined, t: ReturnType<typeof useT>): ReactNode {
  const allHref = `${pathname}?${searchOf(group, { ...filters, scope: 'all' })}`;
  const allAction = filters.scope === 'all' ? undefined : { label: t('library.scope.all'), href: allHref };
  const untagged = searchOf(group, { ...filters, tenantTag: '' });
  if (filters.scope === 'watched') return <EmptyState title={t('library.empty.watched.title')} body={t(group === 'none' ? 'library.empty.watched.body' : 'library.empty.watchedInstruments.body')} />;
  if ((filters.tenantTag ?? '') !== '') {
    return <EmptyState title={t('inventory.empty.noTagMatch.title')} body={t('inventory.empty.noTagMatch.body')} action={{ label: t('inventory.empty.noTagMatch.action'), href: untagged === '' ? pathname : `${pathname}?${untagged}` }} />;
  }
  if (isNarrowed(filters)) {
    return group === 'none' ? (
      <EmptyState title={t('inventory.empty.noMatch.title')} body={t('inventory.empty.noMatch.body')} action={allAction} />
    ) : (
      <EmptyState title={t('inventory.empty.noInstrumentMatch.title')} body={t('inventory.empty.noInstrumentMatch.body')} action={allAction} />
    );
  }
  return <EmptyState title={t('inventory.empty.inScope.title')} body={t('inventory.empty.inScope.body')} action={scopeAction} />;
}

/** The way to the regulatory scope, only for someone the scope page opens for. */
function useScopeAction() {
  const t = useT();
  const permissions = usePermissions();
  const scopePage = findDestination('admin-footprint');
  return scopePage !== undefined && unlocks(scopePage.anyOfPermissions, permissions ?? []) ? { label: t('inventory.empty.inScope.action'), href: scopePage.href } : undefined;
}

/** Group by None: the obligations as one list a page at a time, or the search's hits while a search is on. */
function ObligationList({ filters, pathname, query, head }: { filters: ScreenFilters; pathname: string; query: string; head: (lede?: string) => ReactNode }) {
  const t = useT();
  const ctx = useFormatContext();
  const listQuery = queryOf(filters);
  const paging = usePaging(JSON.stringify(listQuery));
  const obligations = usePagedObligations(listQuery, paging.perPage, paging.page);
  const results = useSearchResults(query === '' ? null : searchRequestOf(filters, query));
  const items = obligations.items;
  const hits = results.data?.items ?? [];
  const bulk = useBulkTagging(items);
  const scopeAction = useScopeAction();
  const allAction = filters.scope === 'all' ? undefined : { label: t('library.scope.all'), href: `${pathname}?${searchOf('none', { ...filters, scope: 'all' })}` };

  let body: ReactNode;
  if (query !== '') {
    body = results.isPending ? (
      <LoadingState rows={3} />
    ) : results.isError ? (
      <ErrorState title={t('inventory.search.errorTitle')} onRetry={() => void results.refetch()} />
    ) : hits.length === 0 ? (
      <EmptyState title={t('inventory.search.noMatch.title')} body={t('inventory.search.noMatch.body')} action={allAction} />
    ) : (
      <>
        <p className="mb-2.5 text-meta text-muted" role="status">
          {t('inventory.search.count', { count: hits.length })}
        </p>
        <div className="grid gap-2" data-search-rows="">
          {hits.map((hit) => (
            <SearchHitRow key={hit.id} hit={hit} query={query} t={t} ctx={ctx} />
          ))}
        </div>
      </>
    );
  } else if (obligations.isPending) {
    body = <LoadingState rows={3} />;
  } else if (obligations.isError) {
    body = <ErrorState title={t('inventory.errorTitle')} onRetry={() => void obligations.refetch()} />;
  } else if (items.length === 0) {
    body = emptyOf(filters, pathname, 'none', scopeAction, t);
  } else {
    body = (
      <>
        {bulk.selectAll}
        <div className="grid gap-2" data-obligation-rows="">
          {items.map((obligation) => (
            <ObligationRow key={obligation.id} obligation={obligation} watched={filters.scope === 'watched'} selection={bulk.selectionFor(obligation)} />
          ))}
        </div>
        {paging.pager(obligations.total, items.length)}
      </>
    );
  }

  return (
    <>
      {head(obligations.isPending || obligations.isError ? undefined : t('inventory.count', { count: obligations.total }))}
      <BulkTagging bulk={bulk} hidden={query !== ''} />
      {body}
    </>
  );
}

const NO_ROWS: readonly Obligation[] = [];

/** The search's own errors, said as the search's: too many searches in a minute, or a phrase or filter it refused; undefined for any other. */
export function searchErrorOf(error: unknown): 'inventory.search.rateLimited' | 'inventory.search.invalid' | undefined {
  const code = problemFrom(error)?.code;
  return code === 'rate_limited' ? 'inventory.search.rateLimited' : code === 'validation_error' ? 'inventory.search.invalid' : undefined;
}

/**
 * Group by Regulation: a page of regulations, each opening in place to its obligations. A
 * page of one regulation, which a link to one opens, starts open; during a search, a
 * regulation found through its obligations starts open to its matches and one found by its
 * name starts closed. The obligation rows in view are the opened regulations', and only they
 * can be selected.
 */
function RegulationList({ filters, pathname, query, searches, head }: { filters: ScreenFilters; pathname: string; query: string; searches: boolean; head: (lede?: string) => ReactNode }) {
  const t = useT();
  const listQuery = instrumentQueryOf(filters, query);
  // A holder of search.use searches the obligations too; anyone else finds regulations by name.
  const searchBody = query !== '' && searches ? instrumentSearchOf(filters, query) : null;
  const paging = usePaging(JSON.stringify(searchBody ?? listQuery), searchBody === null);
  const instruments = usePagedRegulations(listQuery, searchBody, paging.perPage, paging.page);
  const regulations = instruments.items;
  const [toggled, setToggled] = useState<ReadonlySet<string>>(new Set());
  const [toggledFor, setToggledFor] = useState(query);
  if (toggledFor !== query) {
    // A new search opens the regulations it found afresh.
    setToggledFor(query);
    setToggled(new Set());
  }
  const [shown, setShown] = useState<ReadonlyMap<string, readonly Obligation[]>>(new Map());
  const onRows = useCallback((key: string, rows: readonly Obligation[] | null) => {
    setShown((previous) => {
      if ((previous.get(key) ?? null) === rows) return previous;
      const next = new Map(previous);
      if (rows === null) next.delete(key);
      else next.set(key, rows);
      return next;
    });
  }, []);
  const items = regulations.flatMap((regulation) => shown.get(regulation.stableKey) ?? NO_ROWS);
  const bulk = useBulkTagging(items);
  const scopeAction = useScopeAction();
  const search: RegulationSearch | null =
    searchBody === null
      ? null
      : { query, scope: filters.scope, asOf: filters.asOf, applicability: filters.applicability ?? '', complete: instruments.matchesComplete === true, beyondThePage: beyondThePage(filters) };
  const rows: RegulationRows = { query: groupedQueryOf(filters), watched: filters.scope === 'watched', selectionFor: bulk.selectionFor, onRows, search };
  const single = regulations.length === 1;
  const startsOpen = (regulation: Instrument) => (search === null ? single : (regulation.matches?.length ?? 0) > 0 && regulation.foundByName !== true);
  const toggle = (key: string) => {
    const next = new Set(toggled);
    if (next.has(key)) next.delete(key);
    else next.add(key);
    setToggled(next);
  };
  const searchError = query === '' ? undefined : searchErrorOf(instruments.error);
  const allAction = filters.scope === 'all' ? undefined : { label: t('library.scope.all'), href: `${pathname}?${searchOf('regulation', { ...filters, scope: 'all' })}` };

  let body: ReactNode;
  if (instruments.isPending) {
    body = <LoadingState rows={3} />;
  } else if (instruments.isError) {
    body =
      searchError === undefined ? (
        <ErrorState title={t('inventory.errorTitle')} onRetry={() => void instruments.refetch()} />
      ) : (
        <ErrorState title={t('inventory.search.errorTitle')} body={t(searchError)} />
      );
  } else if (regulations.length === 0) {
    body =
      query === '' ? (
        emptyOf(filters, pathname, 'regulation', scopeAction, t)
      ) : (
        <EmptyState title={t('inventory.search.noMatch.title')} body={t('inventory.search.noMatch.body')} action={allAction} />
      );
  } else {
    body = (
      <>
        {query === '' ? null : (
          <p className="mb-2.5 text-meta text-muted" role="status" data-regulation-search-count="">
            {t(search === null ? 'inventory.search.regulationCountByName' : 'inventory.search.regulationCount', { count: instruments.total })}
          </p>
        )}
        {search === null || search.complete ? null : (
          <p className="mb-2.5 text-meta text-muted" data-search-partial="">
            {t('inventory.search.partial')}
          </p>
        )}
        {bulk.selectAll}
        <div className="grid gap-2" data-instrument-rows="">
          {regulations.map((regulation) => (
            <InstrumentRow
              key={regulation.id}
              instrument={regulation}
              // Toggling flips whichever way the row started.
              open={startsOpen(regulation) !== toggled.has(regulation.stableKey)}
              onToggle={() => toggle(regulation.stableKey)}
              rows={rows}
            />
          ))}
        </div>
        {paging.pager(instruments.total, regulations.length)}
      </>
    );
  }

  return (
    <>
      {head(instruments.isPending || instruments.isError ? undefined : t('inventory.instrumentCount', { count: instruments.total }))}
      <BulkTagging bulk={bulk} />
      {body}
    </>
  );
}

/** This tab's history entry keeps the last search (never the address bar), so Back from a regulation's page finds it again. */
const KEPT_SEARCH = 'cwInventorySearch';

function keptSearch(): string {
  if (typeof window === 'undefined') return '';
  const state: unknown = window.history.state;
  const kept = typeof state === 'object' && state !== null ? (state as Record<string, unknown>)[KEPT_SEARCH] : undefined;
  return typeof kept === 'string' ? kept : '';
}

export function InventoryScreen() {
  const t = useT();
  const router = useRouter();
  const pathname = usePathname();
  const params = useSearchParams();
  const permissions = usePermissions();
  const ctx = useFormatContext();
  const group = groupFrom(params);
  const filters = filtersFrom(params);
  // What is in the box, and what the last search ran with, kept in this tab's history entry.
  const [draft, setDraft] = useState(keptSearch);
  const [query, setQuery] = useState(keptSearch);
  const address = params.toString();
  useEffect(() => {
    // The router writes its own state on each filter change, so the search is written again after it.
    window.history.replaceState({ ...(window.history.state as object | null), [KEPT_SEARCH]: query }, '');
  }, [query, address]);

  const hrefOf = (search: string) => (search === '' ? pathname : `${pathname}?${search}`);
  // A link to a tab of the old screen (`tab=instruments`) opens the grouped view, its filters kept.
  const legacy = params.get('tab') === null ? null : hrefOf(searchOf('regulation', filters));
  useEffect(() => {
    if (legacy !== null) router.replace(legacy);
  }, [legacy, router]);

  const apply = (patch: Partial<ScreenFilters>) => router.replace(hrefOf(searchOf(group, { ...filters, ...patch })));
  const regroup = (next: InventoryGroup) => {
    // The search means something else in each grouping, so it starts again.
    setDraft('');
    setQuery('');
    router.replace(hrefOf(searchOf(next, filters)));
  };

  // The hybrid search needs search.use; finding a regulation by name does not.
  const searches = unlocks(['search.use'], permissions ?? []);
  const searchable = group === 'regulation' || searches;

  // The head and the controls above the list. The lede is the list's own total, so it costs no read of its own (NFR-02).
  const head = (lede?: string) => (
    <>
      <PageHead
        title={t('inventory.title')}
        lede={lede}
        actions={
          <Link href="/inventory/updates" className="font-medium underline" data-library-updates-link="">
            {t('inventory.libraryUpdatesLink')}
          </Link>
        }
      />
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2" data-inventory-view="">
        <GroupControl value={group} onChange={regroup} />
        <ScopeControl value={filters.scope} onChange={(scope) => apply({ scope })} />
      </div>
      <div className="mb-4 flex flex-wrap items-center gap-2" data-inventory-filters="">
        {searchable ? (
          <SearchBar
            draft={draft}
            placeholder={t(group === 'none' ? 'inventory.search.placeholder' : searches ? 'inventory.search.groupedPlaceholder' : 'inventory.search.instrumentsPlaceholder')}
            onDraft={setDraft}
            onRun={() => setQuery(draft.trim())}
            onClear={() => {
              setDraft('');
              setQuery('');
            }}
          />
        ) : null}
        <InventoryFilterBar
          filters={{
            ...filters,
            applicability: filters.applicability ?? '',
            complianceStatus: filters.complianceStatus ?? '',
            owner: filters.owner ?? '',
            ownerTeam: filters.ownerTeam ?? '',
            tenantTag: filters.tenantTag ?? '',
            jurisdiction: filters.jurisdiction ?? [],
          }}
          onChange={apply}
        />
      </div>

      {filters.asOf === '' ? null : (
        <Notice className="flex flex-wrap items-center gap-2" data-as-of={filters.asOf}>
          <span>{t('inventory.asOfBanner', { date: formatDate(filters.asOf, ctx) })}</span>
          <Button variant="ghost" size="small" onClick={() => apply({ asOf: '' })}>
            {t('inventory.backToToday')}
          </Button>
        </Notice>
      )}
    </>
  );

  return group === 'regulation' ? (
    <RegulationList key="regulation" filters={filters} pathname={pathname} query={query} searches={searches} head={head} />
  ) : (
    <ObligationList key="none" filters={filters} pathname={pathname} query={query} head={head} />
  );
}
