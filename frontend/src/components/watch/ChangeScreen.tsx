'use client';

import { BackLink } from '@/components/admin/AdminGate';
import { CaseParticipantsPanel } from '@/components/cases/CaseParticipantsPanel';
import { CaseWorkPanels } from '@/components/cases/CaseWorkPanels';
import { Panel } from '@/components/ui/Panel';
import { PillRow } from '@/components/ui/PillRow';
import { ErrorState, LoadingState, NotFoundScreen } from '@/components/ui/States';
import { ChangeCommentsPanel } from '@/components/watch/ChangeCommentsPanel';
import { ChangeDocuments } from '@/components/watch/ChangeDocuments';
import { ChangeObligations } from '@/components/watch/ChangeObligations';
import { ChangeTimeline } from '@/components/watch/ChangeTimeline';
import { SoWhatPanel } from '@/components/watch/SoWhatPanel';
import { useFormatContext } from '@/features/identity/hooks';
import type { PresentedPill } from '@/features/shared/presentation-types';
import { slotTone } from '@/features/shared/tone-by-kind';
import type { ChangeDetail } from '@/features/watch/api';
import { CHANGE_SLOT_ORDER, machineConfirmedBy, presentChange, urgencyOf, workflowStatusOf, type ChangeFacts } from '@/features/watch/change-presentation';
import { useChange } from '@/features/watch/hooks';
import type { Translate } from '@/shared/i18n';
import { useT } from '@/shared/i18n/LocaleProvider';
import { useDocumentTitle } from '@/shared/utils/document-title';
import { RestrictedScreen, forbiddenFrom } from '@/shared/navigation/require-permission';
import { externalHref } from '@/shared/utils/external-href';
import { formatDate, formatPartialDate, type DatePrecision, type FormatContext } from '@/shared/utils/format';
import { hasProblemCode } from '@/shared/utils/problem';

// /watch/[changeId] (design/screens/tenant-change.html; WAT-02, WAT-03,
// WAT-04, INV-06, FP-03). The reform's sourced facts — its header, what
// happened, how it was classified, its timeline, the pages it was found on
// and the duties it affects. The bank's own "So what?" is the panel beside
// "What happened". A bank's change page is also its case: below the
// obligations sit the case's work panels (CaseWorkPanels decides which, from
// the case's category) and its comments, and beside the documents its
// participants. Each panel is its own file, mounted here once; a change
// without a case mounts none of them.
//
// A change's type, flags and scope are library facts that an independent
// agent or a person settles for every bank (D-74), so this screen shows what
// an agent put forward, says when a machine confirmed it, and offers a reader
// of this bank no control that would confirm one. The only writes are
// this bank's own, on its case: the "So what?" and its decision about each
// suggested obligation link (SoWhatPanel, ChangeObligations).

/**
 * The facts the header's pills are made of, in the card's slot order.
 *
 * The urgency is this bank's own where it has a case and the library's
 * suggestion otherwise, exactly as a feed row reads it. The marker follows the
 * type (`typeProvenance`): a type a run put forward is the agent's suggestion
 * until somebody confirms it, and one an independent agent confirmed reads
 * machine-confirmed, never as a person's verification (D-74).
 *
 * Each flag and each scope term now arrives with its own `confidence` and
 * `suggested` beside the vocabulary row, as a feed row has always carried
 * them. The header still shows one marker for the record, because the pill
 * card gives the slot one pill; marking an individual flag or term as a
 * suggestion is a change to that card and to the classification block, not to
 * this mapping.
 */
export function detailFacts(change: ChangeDetail, t: Translate): ChangeFacts {
  const urgency = urgencyOf(change.case === null ? change.suggestedUrgency : (change.case.urgency ?? change.suggestedUrgency));
  const provenance = typeProvenance(change);
  return {
    type: { key: change.changeType.key, label: change.changeType.label },
    ...(urgency === null ? {} : { urgency }),
    flags: change.flags.map((flag) => ({ key: flag.ref.key, label: flag.ref.label })),
    suggested: provenance === 'suggested',
    machineConfirmed: provenance === 'machineConfirmed',
    ...(change.case === null ? {} : { workflowStatus: workflowStatusOf(change.case, t) }),
  };
}

/**
 * What the type's marker says: the agent's suggestion while a run's type is
 * unconfirmed, machine-confirmed once an independent agent confirmed it, and
 * nothing once a person did or when a person filed it.
 */
export function typeProvenance(change: ChangeDetail): 'suggested' | 'machineConfirmed' | null {
  const fact = change.changeTypeFact;
  if (fact?.confirmedOrigin === 'agent') return 'machineConfirmed';
  return change.origin === 'agent' && (fact?.suggested ?? true) ? 'suggested' : null;
}

export function presentChangeDetail(change: ChangeDetail, t: Translate): PresentedPill[] {
  return presentChange(detailFacts(change, t), 'header', t);
}

/** The scope block: one pill per term, tone by the slot. An empty list means no restriction. */
export function presentScopeTerms(change: ChangeDetail): PresentedPill[] {
  return change.terms.map((term, index) => ({
    key: `term:${term.ref.key}`,
    label: term.ref.label,
    tone: slotTone.scopeTerm,
    order: CHANGE_SLOT_ORDER.libraryTags + index,
  }));
}

/** The plain meta text under the title: who issued it, when, how it reached us, and whether it is ours to read. */
export function headMeta(change: ChangeDetail, t: Translate, ctx: FormatContext): string[] {
  const meta = [change.authorityLabel];
  if (change.publishedOn !== null) {
    const date = formatPartialDate(change.publishedOn, (change.publishedPrecision ?? 'day') as DatePrecision, ctx);
    meta.push(t('watch.change.published', { date }));
  }
  if (change.duplicateCount > 0) meta.push(t('watch.row.duplicatesMerged', { count: change.duplicateCount }));
  if (change.model !== null) meta.push(t('watch.change.foundBy', { agent: change.model, date: formatDate(change.firstSeenAt, ctx) }));
  if (!change.inFootprint) meta.push(t('watch.row.outside'));
  return meta;
}

export function ChangeScreen({ changeId }: { changeId: string }) {
  const t = useT();
  const ctx = useFormatContext();
  const query = useChange(changeId);
  useDocumentTitle(query.data?.title);
  const forbidden = forbiddenFrom(query.error);

  if (query.isPending) return <LoadingState rows={3} />;
  if (forbidden !== null) return <RestrictedScreen {...forbidden} />;
  // A change that is not there and a change this bank may not see answer the
  // same 404 on purpose, so the screen says the same thing to both.
  if (hasProblemCode(query.error, 'not_found')) {
    return <NotFoundScreen body={t('watch.change.notFoundBody')} backHref="/watch" backLabel={t('watch.change.backToWatch')} />;
  }
  if (query.isError) return <ErrorState title={t('watch.change.errorTitle')} onRetry={() => void query.refetch()} />;

  const change = query.data;
  // One fixed moment for the whole render, so two timeline entries can never
  // disagree about how many days are left.
  const today = new Date();
  // The header's pills are the one presentation of this record; the
  // classification panel shows the same pills slot by slot rather than
  // choosing a second set of tones for them.
  const pills = presentChangeDetail(change, t);
  const slot = (prefix: string) => pills.filter((pill) => pill.key.startsWith(prefix));
  const urgencySuggested = change.case === null || !change.case.urgencyConfirmed;
  const provenance = typeProvenance(change);
  // Which agents stand behind a machine's confirmation, never read as a person's (D-74).
  const machineConfirmation = machineConfirmedBy([...(change.changeTypeFact ? [change.changeTypeFact] : []), ...change.flags, ...change.terms], t);
  const sourceHref = externalHref(change.sourceUrl);

  return (
    <div data-change={change.stableKey}>
      <BackLink href="/watch" label={t('watch.change.back')} />
      <PillRow pills={pills} />
      <h1 className="mt-1.5 mb-1.5">{change.title}</h1>
      <p className="mb-4 flex flex-wrap items-center gap-x-2.5 gap-y-1 text-meta text-muted">
        {headMeta(change, t, ctx).map((line, index) => (
          // Two facts can read the same, so the position is the key.
          <span key={index}>{line}</span>
        ))}
        {sourceHref === null ? (
          <span>{t('watch.change.source', { source: change.sourceLabel })}</span>
        ) : (
          <a href={sourceHref} rel="noopener noreferrer" target="_blank" className="underline">
            {t('watch.change.source', { source: change.sourceLabel })}
          </a>
        )}
      </p>

      <div className="grid gap-4 lg:grid-cols-[1.4fr_1fr] lg:items-start">
        <div>
          <Panel title={t('watch.change.whatHappened')}>
            <p className="max-w-[70ch]">{change.summary}</p>
            <SoWhatPanel change={change} />
          </Panel>

          <Panel title={t('watch.change.classification')} data-change-classification="">
            <p className="mb-2 text-meta text-muted">{t('watch.change.classificationHint')}</p>
            <dl className="grid grid-cols-1 gap-x-3.5 gap-y-2.5 md:grid-cols-[150px_1fr]">
              <dt className="text-meta text-muted">{t('watch.change.changeType')}</dt>
              <dd className="m-0 flex flex-wrap items-center gap-1.5">
                <PillRow pills={slot('type:')} />
                {provenance === null ? null : (
                  <span className="text-meta text-muted">{t(provenance === 'suggested' ? 'watch.change.suggested' : 'watch.change.machineConfirmed')}</span>
                )}
              </dd>
              <dt className="text-meta text-muted">{t('watch.change.urgency')}</dt>
              <dd className="m-0 flex flex-wrap items-center gap-1.5">
                <PillRow pills={slot('urgency:')} />
                {urgencySuggested ? <span className="text-meta text-muted">{t('watch.change.suggested')}</span> : null}
              </dd>
              <dt className="text-meta text-muted">{t('watch.change.flags')}</dt>
              <dd className="m-0">
                <PillRow pills={slot('flag:')} />
              </dd>
              <dt className="text-meta text-muted">{t('watch.change.scope')}</dt>
              <dd className="m-0">
                {change.terms.length === 0 ? (
                  <span className="text-meta text-muted">{t('scope.notSpecific')}</span>
                ) : (
                  <PillRow pills={presentScopeTerms(change)} />
                )}
              </dd>
            </dl>
            {machineConfirmation === null ? null : <p className="mt-2 text-meta text-muted" data-machine-confirmed="">{machineConfirmation}</p>}
          </Panel>

          <Panel title={t('watch.change.obligations')}>
            <ChangeObligations change={change} />
          </Panel>

          {change.case === null ? null : (
            <>
              <CaseWorkPanels change={change} workflow={change.case} />
              <ChangeCommentsPanel change={change} workflow={change.case} />
            </>
          )}
        </div>

        <div>
          <Panel title={t('watch.change.timeline')}>
            <ChangeTimeline events={change.events} today={today} />
          </Panel>
          <Panel title={t('watch.change.documents')}>
            <ChangeDocuments documents={change.documents} />
          </Panel>
          {change.case === null ? null : <CaseParticipantsPanel change={change} workflow={change.case} />}
          <Panel title={t('watch.change.record')}>
            <dl className="grid grid-cols-1 gap-x-3.5 gap-y-2.5 md:grid-cols-[120px_1fr]">
              <dt className="text-meta text-muted">{t('watch.change.stableKey')}</dt>
              <dd className="m-0">
                <code className="font-mono text-meta">{change.stableKey}</code>
              </dd>
              <dt className="text-meta text-muted">{t('watch.change.registered')}</dt>
              <dd className="m-0 text-meta">{formatDate(change.firstSeenAt, ctx)}</dd>
            </dl>
          </Panel>
        </div>
      </div>
    </div>
  );
}
