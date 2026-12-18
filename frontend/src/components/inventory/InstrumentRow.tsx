'use client';

import { ChevronDown } from 'lucide-react';
import Link from 'next/link';
import { useEffect, type ReactNode } from 'react';

import { ObligationRow, type RowSelection } from '@/components/inventory/ObligationRow';
import { PillRow } from '@/components/ui/PillRow';
import { ErrorState, LoadingState } from '@/components/ui/States';
import { useFormatContext } from '@/features/identity/hooks';
import { useObligations } from '@/features/library/hooks';
import { DIRECTIVE_LEVEL, presentInstrument, type InstrumentFacts } from '@/features/library/instrument-presentation';
import type { Instrument, Obligation, ObligationQuery, ScopeFilter } from '@/features/library/types';
import { inForceLabel } from '@/features/library/version-presentation';
import type { Translate } from '@/shared/i18n';
import { useT } from '@/shared/i18n/LocaleProvider';
import { cn } from '@/shared/utils/cn';
import type { FormatContext } from '@/shared/utils/format';

// One regulation of the inventory grouped by regulation (INV-01, INV-03, FP-03; INV-S24).
// The API sends facts; the pills come from presentInstrument, shared with the
// instrument card's header. A row the footprint would hide is dashed, exactly like an
// obligation row. The row says how many of its obligations the library holds, how many
// fall in the scope and, for a reader of the register, how many are still to decide and
// how many open gaps they carry, all from the page's one read. It opens in place to its
// obligations, the same rows as the flat list, read only when opened and a page at most,
// with the rest on the regulation's own page. While the inventory's search finds some of
// them (INV-S25), it opens to those alone, best first, from the page's one read, says how many
// of its obligations match ("at least" when the search may have left one out), and leads to
// the regulation's page with the phrase after #, which that page reads once and clears, so
// the phrase never stays in an address. A regulation the search found by its name says so.

/** The facts the pill contract reads, from the row the API sent. */
export function factsOf(instrument: Instrument): InstrumentFacts {
  return {
    instrument: { key: instrument.stableKey, label: instrument.shortName },
    level: { key: instrument.level.key, label: instrument.level.label },
    levelKind: instrument.level.kind,
    binding: instrument.binding,
    jurisdiction: { key: instrument.jurisdiction.key, label: instrument.jurisdiction.label },
    regime: { key: instrument.regime.key, label: instrument.regime.label },
  };
}

/** The meta line: who issued it, when it took effect, what it implements and, unless the row says so itself, how many obligations it carries. */
export function metaOf(instrument: Instrument, t: Translate, ctx: FormatContext, withCount = true): string[] {
  const meta: string[] = [];
  if (instrument.authority !== null) meta.push(instrument.authority.name);
  meta.push(inForceLabel(instrument.inForceFrom, instrument.inForceTo, t, ctx));
  if (instrument.implementsNote !== '') meta.push(t('inventory.instrument.implementsMeta', { note: instrument.implementsNote }));
  if (withCount) meta.push(t('inventory.count', { count: instrument.obligationCount }));
  return meta;
}

/** The row's counts in words; the register's two only for a reader of the register, who alone is sent them. */
export function countsOf(counts: Instrument['counts'], t: Translate): { key: string; text: string }[] {
  const rows = [
    { key: 'inLibrary', text: t('inventory.regulation.inLibrary', { count: counts.inLibrary }) },
    { key: 'inScope', text: t('inventory.regulation.inScope', { count: counts.inScope }) },
  ];
  if (counts.undecided !== null) rows.push({ key: 'undecided', text: t('inventory.regulation.undecided', { count: counts.undecided }) });
  if (counts.openGaps !== null) rows.push({ key: 'openGaps', text: t('inventory.regulation.openGaps', { count: counts.openGaps }) });
  return rows;
}

/** What a regulation with no obligation in view says instead of opening. */
function emptyOf(instrument: Instrument, t: Translate): string {
  if (instrument.counts.inLibrary > 0) return t('inventory.regulation.noneInView');
  return t(instrument.level.key === DIRECTIVE_LEVEL ? 'inventory.instrument.applies.directive' : 'inventory.instrument.applies.none');
}

export interface RegulationRows {
  /** The obligations filters, which the row narrows to its own regulation. */
  query: ObligationQuery;
  watched: boolean;
  selectionFor: (obligation: Obligation) => RowSelection | undefined;
  /** The rows on screen under this regulation, or null once they are not, so a selection names only what is in view. */
  onRows: (key: string, rows: readonly Obligation[] | null) => void;
  /** The search that found the rows' matches, and whether they are every match there is; null without one. */
  search: RegulationSearch | null;
}

export interface RegulationSearch {
  query: string;
  scope: ScopeFilter;
  /** The date in view, or '' for today. */
  asOf: string;
  /** The bank's answer the obligations must have, or ''. */
  applicability: string;
  complete: boolean;
  /** Whether a filter is set that the regulation's page cannot keep, so its count may differ. */
  beyondThePage: boolean;
}

/**
 * The regulation's page running the same search, after #, which the browser leaves out of the
 * page's request and the page clears once read: the phrase, the scope, the date and, in the
 * bank's scope, the answer, the filters the page keeps.
 */
export function searchOnPageHref(instrument: Instrument, search: RegulationSearch): string {
  const asked = new URLSearchParams({ q: search.query });
  if (search.scope !== 'in') asked.set('scope', search.scope);
  if (search.asOf !== '') asked.set('asOf', search.asOf);
  if (search.scope === 'in' && search.applicability !== '') asked.set('applicability', search.applicability);
  return `/inventory/instruments/${instrument.id}#${asked.toString()}`;
}

export function InstrumentRow({ instrument, open, onToggle, rows }: { instrument: Instrument; open: boolean; onToggle: () => void; rows: RegulationRows }) {
  const t = useT();
  const ctx = useFormatContext();
  const panel = `regulation-${instrument.id}`;
  // The toggle and the links name the regulation to a screen reader by its short name.
  const named = `${panel}-short`;
  const matches = rows.search === null ? [] : (instrument.matches ?? []);
  const showsMatches = open && matches.length > 0;
  let fold: ReactNode;
  if (instrument.obligationCount === 0) {
    fold = (
      <p className="mt-2 text-meta text-muted" data-regulation-empty="">
        {emptyOf(instrument, t)}
      </p>
    );
  } else {
    fold = (
      <button type="button" aria-expanded={open} aria-controls={panel} aria-describedby={named} onClick={onToggle} className="mt-2 inline-flex min-h-9 items-center gap-1.5 rounded-control text-meta font-medium hover:underline" data-regulation-toggle="">
        <ChevronDown aria-hidden className={cn('size-4 transition-transform', open && 'rotate-180')} />
        {showsMatches ? t('inventory.regulation.hideMatches') : open ? t('inventory.regulation.hide') : matches.length > 0 ? t('inventory.regulation.showMatches', { count: matches.length }) : t('inventory.regulation.show', { count: instrument.obligationCount })}
      </button>
    );
  }
  return (
    <section
      aria-labelledby={`${panel}-name`}
      data-instrument={instrument.stableKey}
      data-outside-footprint={instrument.inFootprint ? undefined : ''}
      className={cn('rounded-card border bg-surface shadow-xs', instrument.inFootprint ? 'border-line' : 'border-dashed border-line-control')}
    >
      <div className="px-4 pt-3.5 pb-1.5">
        <PillRow pills={presentInstrument(factsOf(instrument), t)} />
        <span id={named} hidden>
          {instrument.shortName}
        </span>
        <h3 id={`${panel}-name`} className="my-1.5 font-semibold">
          <Link href={`/inventory/instruments/${instrument.id}`} prefetch={false} className="hover:underline">
            {instrument.name === null ? instrument.shortName : instrument.name.text}
          </Link>
        </h3>
        <p className="flex flex-wrap items-center gap-x-2.5 gap-y-1 text-meta text-muted">
          {metaOf(instrument, t, ctx, false).map((line, index) => (
            // Two facts can read the same, so the position is the key.
            <span key={index}>{line}</span>
          ))}
          {rows.search !== null && instrument.foundByName === true ? <span data-found-by-name="">{t('inventory.regulation.foundByName')}</span> : null}
        </p>
        <ul aria-label={t('inventory.regulation.countsLabel')} className="m-0 mt-1.5 flex list-none flex-wrap gap-x-3 gap-y-1 p-0 text-meta" data-regulation-counts="">
          {countsOf(instrument.counts, t).map((row) => (
            <li key={row.key} data-count={row.key}>
              {row.text}
            </li>
          ))}
        </ul>
        {fold}
      </div>
      {open && instrument.obligationCount > 0 ? (
        <div id={panel} className="border-t border-line bg-subtle px-3 py-3">
          {rows.search !== null && matches.length > 0 ? (
            <RegulationMatches instrument={instrument} matches={matches} search={rows.search} rows={rows} named={named} />
          ) : (
            <RegulationObligations instrument={instrument} rows={rows} />
          )}
        </div>
      ) : null}
    </section>
  );
}

/** The obligations of one opened regulation: a page at most, the same rows as the flat list, and the way to the rest. */
function RegulationObligations({ instrument, rows }: { instrument: Instrument; rows: RegulationRows }) {
  const t = useT();
  const { query, watched, selectionFor, onRows } = rows;
  const key = instrument.stableKey;
  const list = useObligations({ ...query, instrument: key });
  const items = list.data?.items;
  useEffect(() => {
    if (items !== undefined) onRows(key, items);
  }, [key, items, onRows]);
  useEffect(() => () => onRows(key, null), [key, onRows]);

  if (list.isPending) return <LoadingState rows={2} />;
  if (list.isError) return <ErrorState title={t('inventory.instrument.obligationsErrorTitle')} onRetry={() => void list.refetch()} />;
  if (list.data.items.length === 0) return <p className="px-1 text-meta text-muted">{t('inventory.regulation.noneInView')}</p>;
  return (
    <>
      <div className="grid gap-2" data-regulation-rows="">
        {list.data.items.map((obligation) => (
          <ObligationRow key={obligation.id} obligation={obligation} watched={watched} selection={selectionFor(obligation)} />
        ))}
      </div>
      {list.data.total > list.data.items.length ? (
        <Link
          href={`/inventory/instruments/${instrument.id}`}
          prefetch={false}
          aria-describedby={`regulation-${instrument.id}-short`}
          className="mt-2.5 inline-block px-1 text-meta font-medium underline underline-offset-[3px]"
          data-regulation-show-all=""
        >
          {t('inventory.regulation.showAll', { count: list.data.total })}
        </Link>
      ) : null}
    </>
  );
}

/** The obligations of one opened regulation the search found, best first, how many of its obligations they are, and the way to the same search on its page. */
function RegulationMatches({ instrument, matches, search, rows, named }: { instrument: Instrument; matches: readonly Obligation[]; search: RegulationSearch; rows: RegulationRows; named: string }) {
  const t = useT();
  const { watched, selectionFor, onRows } = rows;
  const key = instrument.stableKey;
  useEffect(() => {
    onRows(key, matches);
  }, [key, matches, onRows]);
  useEffect(() => () => onRows(key, null), [key, onRows]);
  const counted = { count: matches.length, total: instrument.obligationCount };
  const counting = `regulation-${instrument.id}-matches`;
  return (
    <>
      <p id={counting} className="mb-2.5 px-1 text-meta text-muted" data-regulation-matches={search.complete ? 'every' : 'at-least'}>
        {search.complete ? t('inventory.regulation.matchCount', counted) : t('inventory.regulation.matchCountAtLeast', counted)}
      </p>
      <div role="group" aria-labelledby={counting} className="grid gap-2" data-regulation-rows="">
        {matches.map((obligation) => (
          <ObligationRow key={obligation.id} obligation={obligation} watched={watched} selection={selectionFor(obligation)} />
        ))}
      </div>
      <Link
        href={searchOnPageHref(instrument, search)}
        prefetch={false}
        aria-describedby={named}
        className="mt-2.5 inline-block px-1 text-meta font-medium underline underline-offset-[3px]"
        data-regulation-search-link=""
      >
        {t(search.beyondThePage ? 'inventory.regulation.searchOnPageWithout' : 'inventory.regulation.searchOnPage', { query: search.query })}
      </Link>
    </>
  );
}
