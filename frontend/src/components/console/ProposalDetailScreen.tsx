'use client';

import { useId, useState, type ReactNode } from 'react';

import { BackLink } from '@/components/admin/AdminGate';
import { ProposalCorrectionForm } from '@/components/console/ProposalCorrectionForm';
import { RejectProposalDialog } from '@/components/console/RejectProposalDialog';
import { Button, ButtonBar } from '@/components/ui/Button';
import { Notice } from '@/components/ui/Notice';
import { Panel } from '@/components/ui/Panel';
import { PillRow } from '@/components/ui/PillRow';
import { ErrorState, LoadingState, NotFoundScreen, ProblemAlert } from '@/components/ui/States';
import { SwatchPair } from '@/components/ui/Swatch';
import { useJurisdictions } from '@/features/footprint/hooks';
import { useFormatContext } from '@/features/identity/hooks';
import { useApproveProposal, useProposal, useScopeTermLabels } from '@/features/proposals/hooks';
import {
  agentCorrectionLine,
  bindingLabel,
  decisionLine,
  decisionNoteLine,
  fieldSourceLabel,
  fieldSourceGroups,
  instrumentSummaryPayloadOf,
  translationsPayloadOf,
  instrumentPayloadOf,
  isObligationVersion,
  isVocabularyKind,
  labelOfKey,
  languageTextLabel,
  languageTexts,
  newObligationPayloadOf,
  obligationPayloadOf,
  presentProposal,
  proposerLine,
  provisionPayloadOf,
  provisionsChange,
  scopeTermPills,
  vocabularyPayloadOf,
  type LanguageMarks,
  type LanguageText,
} from '@/features/proposals/proposal-presentation';
import type { ProposalDetail, ProposalRow } from '@/features/proposals/types';
import { isLong } from '@/features/library/rule-words-presentation';
import { languageName } from '@/features/library/version-presentation';
import { useVocabularyValues } from '@/features/vocabularies/hooks';
import { listLabel, presentVocabularyValue } from '@/features/vocabularies/vocabulary-presentation';
import { useT } from '@/shared/i18n/LocaleProvider';
import { useDocumentTitle } from '@/shared/utils/document-title';
import { RestrictedScreen, forbiddenFrom } from '@/shared/navigation/require-permission';
import { cn } from '@/shared/utils/cn';
import { externalHref } from '@/shared/utils/external-href';
import { datePrecisionOf, formatDate, formatDateTime, formatPartialDate } from '@/shared/utils/format';
import { hasProblemCode } from '@/shared/utils/problem';

// /console/queue/[proposalId] (design/screens/console-queue.html; PRO-01,
// PRO-02, PRO-03, AC-PRO2). The source sits beside "What changes" so a
// reviewer never approves without the excerpt in view; the proposer never
// approves their own proposal, and the screen replaces Approve with the
// four-eyes notice rather than hiding why the control is unavailable — the
// server still refuses it (409 four_eyes_violation) if it is ever called.
// Whether the reader filed it is the server's own `isMine`. An agent that
// decided or corrected it is named as an agent, never in a person's slot.
//
// "What changes" shows the proposed text plainly; a console session has no
// tenant, so there is no "Open the obligation" link to a tenant-scoped page.
// Every text says what it is (D-142): the rule's own words and an authority's
// name mark their original, an official text and a machine translation;
// bleqq's own wording, a duty's title or a summary, names its language only.

/** The proposal's sources, at the bottom of the card that shows what it changes or adds. */
function SourceSection({ proposal }: { proposal: ProposalRow }) {
  const t = useT();
  const ctx = useFormatContext();
  const groups = fieldSourceGroups(proposal.fieldSources ?? {});
  const label = (field: string) => fieldSourceLabel(field, (code) => languageName(code, ctx.locale), t);
  return (
    <div className="mt-4 border-t border-line pt-3" data-proposal-sources="">
      <h3 className="microlabel mb-1 text-muted">{t('console.queue.detail.sourcePanel')}</h3>
      {proposal.sourceLabel !== '' ? (
        <p className="mb-2 flex flex-wrap items-center gap-x-1.5">
          <span>{proposal.sourceLabel}</span>
          {proposal.sourceUrl === '' ? null : externalHref(proposal.sourceUrl) === null ? (
            <span className="break-all">{proposal.sourceUrl}</span>
          ) : (
            <a href={proposal.sourceUrl} target="_blank" rel="noopener noreferrer" className="underline">
              {t('console.queue.detail.openSource')}
            </a>
          )}
        </p>
      ) : null}
      {groups.length > 0 ? (
        <ul className="m-0 grid list-none gap-2 p-0 text-meta" data-source-groups="">
          {groups.map(({ url, fields }) => (
            <li key={url} data-source-group={url}>
              {url === proposal.sourceUrl ? <span className="font-medium">{t('console.queue.detail.sameSource')}</span> : <MaybeLink href={url} />}
              <p className="mt-0.5 text-muted">{fields.map(label).join(', ')}</p>
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

/** An old value and the one that replaces it, each on its line (D-144). */
function WasBecomes({ was, becomes }: { was: ReactNode; becomes: ReactNode }) {
  const t = useT();
  return (
    <dl className="m-0 grid grid-cols-[auto_1fr] gap-x-2 gap-y-0.5">
      <dt className="text-meta text-muted">{t('console.queue.detail.was')}</dt>
      <dd className="m-0 text-muted line-through" data-was="">
        {was}
      </dd>
      <dt className="text-meta text-muted">{t('console.queue.detail.becomes')}</dt>
      <dd className="m-0" data-becomes="">
        {becomes}
      </dd>
    </dl>
  );
}

/** Provisions named as the law numbers them, with their keys. */
function CitedList({ provisions, field }: { provisions: ProposalDetail['provisionsAdded']; field: string }) {
  return (
    <ul className="m-0 grid list-none gap-1 p-0" data-provisions={field}>
      {(provisions ?? []).map((cited) => (
        <li key={cited.key}>
          <span className="mr-2">{cited.referenceLabel}</span>
          <span className="font-mono text-meta text-muted">{cited.key}</span>
        </li>
      ))}
    </ul>
  );
}

function ObligationChanges({ proposal, footer }: { proposal: ProposalDetail; footer: ReactNode }) {
  const t = useT();
  const ctx = useFormatContext();
  const payload = obligationPayloadOf(proposal);
  const terms = payload?.terms ?? null;
  const { labelOf } = useScopeTermLabels(terms ?? []);
  if (payload === null) return <Panel>{footer}</Panel>;
  const added = proposal.provisionsAdded ?? [];
  const removed = proposal.provisionsRemoved ?? [];
  const cites = provisionsChange(proposal);
  return (
    <Panel title={t('console.queue.detail.whatChanges')} data-proposal-changes="">
      <LanguageTextBlocks
        heading={t('console.queue.detail.proposedText')}
        texts={payload.summaries}
        originalLanguage={payload.originalLanguage}
        marks={{ isMachine: payload.isMachine, bleqqWording: true }}
        field="summaries"
      />
      <dl className="grid grid-cols-1 gap-x-3.5 gap-y-2 md:grid-cols-[140px_1fr]">
        <dt className="text-meta text-muted">{t('console.queue.detail.titles')}</dt>
        <dd className="m-0" data-proposal-fact="titles">
          {proposal.titleAfter == null ? t('console.queue.detail.titleUnchanged') : <WasBecomes was={proposal.titleBefore} becomes={proposal.titleAfter} />}
        </dd>
        <dt className="text-meta text-muted">{t('console.queue.field.refLabel')}</dt>
        <dd className="m-0" data-proposal-fact="refLabel">
          {proposal.refLabelAfter == null ? t('console.queue.detail.citationUnchanged') : <WasBecomes was={proposal.refLabelBefore} becomes={proposal.refLabelAfter} />}
        </dd>
        <dt className="text-meta text-muted">{t('console.queue.field.provisions')}</dt>
        <dd className="m-0 grid gap-2" data-proposal-fact="provisions">
          {cites === 'untouched' ? t('console.queue.detail.provisionsUnchanged') : cites === 'same' ? t('console.queue.detail.provisionsSame') : null}
          {added.length > 0 ? (
            <div>
              <p className="microlabel mb-1 text-muted">{t('console.queue.detail.provisionsAdded')}</p>
              <CitedList provisions={added} field="added" />
            </div>
          ) : null}
          {removed.length > 0 ? (
            <div>
              <p className="microlabel mb-1 text-muted">{t('console.queue.detail.provisionsRemoved')}</p>
              <CitedList provisions={removed} field="removed" />
            </div>
          ) : null}
        </dd>
        <dt className="text-meta text-muted">{t('console.queue.detail.effectiveDate')}</dt>
        <dd className="m-0">{payload.effectiveFrom ? formatDate(payload.effectiveFrom, ctx) : t('common.never')}</dd>
        <dt className="text-meta text-muted">{t('console.queue.detail.scope')}</dt>
        <dd className="m-0">{terms === null ? t('console.queue.detail.scopeUnchanged') : <PillRow pills={scopeTermPills(terms, labelOf)} />}</dd>
      </dl>
      {footer}
    </Panel>
  );
}

/** One language's text: its label in the reader's language, outside the text's, and the text with its own line breaks, clamped when long. */
function LanguageTextBlock({ language, text, mark }: LanguageText) {
  const t = useT();
  const ctx = useFormatContext();
  const textId = useId();
  const [expanded, setExpanded] = useState(false);
  const long = isLong(text);
  return (
    <div className="rounded-card border border-line bg-surface-2 p-3" data-language={language}>
      <p className="mb-1 text-meta text-muted">{languageTextLabel(mark, languageName(language, ctx.locale), t)}</p>
      <p id={textId} lang={language} className={cn('whitespace-pre-wrap', long && !expanded && 'max-h-80 overflow-hidden')}>
        {text}
      </p>
      {long ? (
        <Button variant="ghost" size="small" className="mt-2" aria-expanded={expanded} aria-controls={textId} onClick={() => setExpanded(!expanded)}>
          {expanded ? t('inventory.obligation.showLess') : t('inventory.obligation.showAll')}
        </Button>
      ) : null}
    </div>
  );
}

/**
 * A text per content language, the one written first, each marked for what it is (AUD-02,
 * D-142): the rule's original, an official text or a machine translation; bleqq's own
 * wording names its languages only.
 */
function LanguageTextBlocks({ heading, texts, originalLanguage, marks, field }: { heading: string; texts: Record<string, string>; originalLanguage: string; marks: LanguageMarks; field: string }) {
  return (
    <div className="mb-3" data-proposal-fact={field}>
      <p className="microlabel mb-1 text-muted">{heading}</p>
      <div className="grid gap-2">
        {languageTexts(texts, originalLanguage, marks).map((entry) => (
          <LanguageTextBlock key={entry.language} {...entry} />
        ))}
      </div>
    </div>
  );
}

/** One fact of a new record: its label, in the words the source panel uses, and its value. */
function Fact({ field, label, children }: { field: string; label: string; children: ReactNode }) {
  return (
    <>
      <dt className="text-meta text-muted">{label}</dt>
      <dd className="m-0 min-w-0 break-words" data-proposal-fact={field}>
        {children}
      </dd>
    </>
  );
}

const FACTS = 'grid grid-cols-1 gap-x-3.5 gap-y-2 md:grid-cols-[140px_1fr]';

/** An address shown as a link only when it is one (H26); otherwise as plain text. */
function MaybeLink({ href }: { href: string }) {
  return externalHref(href) === null ? (
    <span className="break-all">{href}</span>
  ) : (
    <a href={href} target="_blank" rel="noopener noreferrer" className="break-all underline">
      {href}
    </a>
  );
}

// What a new instrument would add (D-118: the library baseline's first pass). Labels come
// from the reads a console session may make: the level's list, the jurisdictions, the
// regime's terms. The authority is shown by its key: its read, GET /authorities, needs
// `library.read`, which no platform role holds.
function NewInstrumentFacts({ proposal, footer }: { proposal: ProposalRow; footer: ReactNode }) {
  const t = useT();
  const ctx = useFormatContext();
  const payload = instrumentPayloadOf(proposal);
  const levels = useVocabularyValues('instrument_level', true, payload !== null);
  const jurisdictions = useJurisdictions();
  const { labelOf } = useScopeTermLabels(payload === null ? [] : [payload.regime]);
  if (payload === null) return <Panel>{footer}</Panel>;
  const eli = payload.eliUri ?? '';
  const implementsNote = payload.implementsNote ?? '';
  return (
    <Panel title={t('console.queue.detail.whatItAdds')} data-proposal-record={proposal.kind}>
      <LanguageTextBlocks heading={t('console.queue.detail.titles')} texts={payload.titles} originalLanguage={payload.originalLanguage} marks={{ isMachine: payload.isMachine }} field="titles" />
      <dl className={FACTS}>
        <Fact field="shortName" label={t('console.queue.field.shortName')}>
          {payload.shortName}
        </Fact>
        <Fact field="officialRef" label={t('console.queue.field.officialRef')}>
          {payload.officialRef}
        </Fact>
        {eli === '' ? null : (
          <Fact field="eliUri" label={t('console.queue.field.eliUri')}>
            <MaybeLink href={eli} />
          </Fact>
        )}
        <Fact field="level" label={t('console.queue.field.level')}>
          {labelOfKey(levels.data, payload.level)}
        </Fact>
        <Fact field="binding" label={t('console.queue.field.binding')}>
          {bindingLabel(payload.binding, t)}
        </Fact>
        <Fact field="jurisdiction" label={t('console.queue.field.jurisdiction')}>
          {labelOfKey(jurisdictions.data, payload.jurisdiction)}
        </Fact>
        <Fact field="authority" label={t('console.queue.field.authority')}>
          {payload.authority ?? t('console.queue.detail.notSet')}
        </Fact>
        <Fact field="regime" label={t('console.queue.field.regime')}>
          {labelOf(payload.regime)}
        </Fact>
        <Fact field="inForceFrom" label={t('console.queue.field.inForceFrom')}>
          {payload.inForceFrom ? formatPartialDate(payload.inForceFrom, datePrecisionOf(payload.inForceFromPrecision), ctx) : t('console.queue.detail.notSet')}
        </Fact>
        <Fact field="inForceTo" label={t('console.queue.field.inForceTo')}>
          {payload.inForceTo ? formatPartialDate(payload.inForceTo, datePrecisionOf(payload.inForceToPrecision), ctx) : t('console.queue.detail.noEnd')}
        </Fact>
        {implementsNote === '' ? null : (
          <Fact field="implementsNote" label={t('console.queue.field.implementsNote')}>
            {implementsNote}
          </Fact>
        )}
      </dl>
      {footer}
    </Panel>
  );
}

// What a new obligation would add (D-118: each duty once its instrument is approved). Its
// instrument is named by the key the payload carries and by the short name the library
// holds under it, which the detail read answers (`instrumentShortName`).
function NewObligationFacts({ proposal, footer }: { proposal: ProposalDetail; footer: ReactNode }) {
  const t = useT();
  const ctx = useFormatContext();
  const payload = newObligationPayloadOf(proposal);
  const dutyTypes = useVocabularyValues('duty_type', true, payload !== null);
  const terms = payload?.terms ?? [];
  const { labelOf } = useScopeTermLabels(terms);
  if (payload === null) return <Panel>{footer}</Panel>;
  return (
    <Panel title={t('console.queue.detail.whatItAdds')} data-proposal-record={proposal.kind}>
      <dl className={cn(FACTS, 'mb-3')}>
        <Fact field="instrument" label={t('console.queue.field.instrument')}>
          {proposal.instrumentShortName === '' ? null : <span className="mr-2">{proposal.instrumentShortName}</span>}
          <span className="font-mono text-meta text-muted">{payload.instrument}</span>
          {proposal.instrumentShortName === '' ? <span className="block text-meta text-muted">{t('console.queue.detail.instrumentNotHeld')}</span> : null}
        </Fact>
      </dl>
      <LanguageTextBlocks heading={t('console.queue.detail.titles')} texts={payload.titles} originalLanguage={payload.originalLanguage} marks={{ isMachine: payload.isMachine, bleqqWording: true }} field="titles" />
      <LanguageTextBlocks heading={t('console.queue.detail.summaries')} texts={payload.summaries} originalLanguage={payload.originalLanguage} marks={{ isMachine: payload.isMachine, bleqqWording: true }} field="summaries" />
      <dl className={FACTS}>
        <Fact field="refLabel" label={t('console.queue.field.refLabel')}>
          {payload.refLabel}
        </Fact>
        <Fact field="dutyType" label={t('console.queue.field.dutyType')}>
          {labelOfKey(dutyTypes.data, payload.dutyType)}
        </Fact>
        <Fact field="effectiveFrom" label={t('console.queue.field.effectiveFrom')}>
          {payload.effectiveFrom ? formatPartialDate(payload.effectiveFrom, datePrecisionOf(payload.effectiveFromPrecision), ctx) : t('console.queue.detail.sinceDutyBegan')}
        </Fact>
        <Fact field="terms" label={t('console.queue.field.scope')}>
          {terms.length === 0 ? t('console.queue.detail.noTerms') : <PillRow pills={scopeTermPills(terms, labelOf)} />}
        </Fact>
      </dl>
      {footer}
    </Panel>
  );
}

function NewSummaryFacts({ proposal, footer }: { proposal: ProposalDetail; footer: ReactNode }) {
  const t = useT();
  const payload = instrumentSummaryPayloadOf(proposal);
  if (payload === null) return <Panel>{footer}</Panel>;
  return (
    <Panel title={t('console.queue.detail.whatItAdds')} data-proposal-record={proposal.kind}>
      <dl className={cn(FACTS, 'mb-3')}>
        <Fact field="instrument" label={t('console.queue.field.instrument')}>
          {proposal.instrumentShortName === '' ? null : <span className="mr-2">{proposal.instrumentShortName}</span>}
          <span className="font-mono text-meta text-muted">{payload.instrument}</span>
          {proposal.instrumentShortName === '' ? <span className="block text-meta text-muted">{t('console.queue.detail.instrumentNotHeld')}</span> : null}
        </Fact>
      </dl>
      <LanguageTextBlocks heading={t('console.queue.detail.summary')} texts={payload.summaries} originalLanguage={payload.originalLanguage} marks={{ isMachine: payload.isMachine, bleqqWording: true }} field="summaries" />
      {footer}
    </Panel>
  );
}

// A law's own words (D-142): a provision new to the library, or a new text of one it holds,
// as the reviewer is about to approve it. Each text in a block of its own, the original
// first: the language the authority published in, which governs, then any text it also
// published itself, then the machine translations. The structure a new provision adds
// (where it sits, how it is cited, its kind and heading) comes first, and the obligations
// approval ties it to last. The regulation is named by the key the payload carries.
function NewProvisionFacts({ proposal, footer }: { proposal: ProposalDetail; footer: ReactNode }) {
  const t = useT();
  const ctx = useFormatContext();
  const payload = provisionPayloadOf(proposal);
  const kinds = useVocabularyValues('provision_kind', true, payload?.provisionKind !== undefined);
  if (payload === null) return <Panel>{footer}</Panel>;
  const heading = payload.heading ?? '';
  const obligations = payload.obligations ?? [];
  return (
    <Panel title={t('console.queue.detail.whatItAdds')} data-proposal-record={proposal.kind}>
      <dl className={cn(FACTS, 'mb-3')}>
        {payload.instrument === undefined ? null : (
          <Fact field="instrument" label={t('console.queue.field.instrument')}>
            {proposal.instrumentShortName === '' ? null : <span className="mr-2">{proposal.instrumentShortName}</span>}
            <span className="font-mono text-meta text-muted">{payload.instrument}</span>
          </Fact>
        )}
        {payload.parent == null ? null : (
          <Fact field="parent" label={t('console.queue.field.parent')}>
            <span className="font-mono text-meta">{payload.parent}</span>
          </Fact>
        )}
        {payload.refLabel === undefined ? null : (
          <Fact field="refLabel" label={t('console.queue.field.refLabel')}>
            {payload.refLabel}
          </Fact>
        )}
        {payload.provisionKind === undefined ? null : (
          <Fact field="provisionKind" label={t('console.queue.field.provisionKind')}>
            {labelOfKey(kinds.data, payload.provisionKind)}
          </Fact>
        )}
        {heading === '' ? null : (
          <Fact field="heading" label={t('console.queue.field.heading')}>
            <span lang={payload.originalLanguage}>{heading}</span>
          </Fact>
        )}
        {payload.effectiveFrom ? (
          <Fact field="effectiveFrom" label={t('console.queue.field.effectiveFrom')}>
            {formatPartialDate(payload.effectiveFrom, datePrecisionOf(payload.effectiveFromPrecision), ctx)}
          </Fact>
        ) : null}
      </dl>
      <LanguageTextBlocks
        heading={t('console.queue.detail.ruleWords')}
        texts={payload.texts}
        originalLanguage={payload.originalLanguage}
        // A law's text is its original, the authority's own in an official language, or a
        // machine translation: nothing else, whatever the payload's isMachine says (D-142).
        marks={{ isMachine: true, officialLanguages: payload.officialLanguages }}
        field="texts"
      />
      <dl className={FACTS}>
        <Fact field="obligations" label={t('console.queue.field.obligations')}>
          {obligations.length === 0 ? (
            t('console.queue.detail.noObligations')
          ) : (
            <ul className="m-0 grid list-none gap-1 p-0">
              {obligations.map((key) => (
                <li key={key} className="font-mono text-meta">
                  {key}
                </li>
              ))}
            </ul>
          )}
        </Fact>
      </dl>
      {footer}
    </Panel>
  );
}

// A record's machine translations (D-129): each language block beside the original it was
// translated from, which the detail read answers, so the reviewer reads the two together.
function NewTranslationsFacts({ proposal, footer }: { proposal: ProposalDetail; footer: ReactNode }) {
  const t = useT();
  const payload = translationsPayloadOf(proposal);
  if (payload === null) return <Panel>{footer}</Panel>;
  const blocks = [
    // An instrument's title is the authority's own name; a duty's title and every summary are bleqq's wording.
    { field: 'titles', heading: t('console.queue.detail.titles'), texts: payload.titles, original: proposal.originalTitle, from: payload.titlesFrom ?? '', bleqqWording: payload.target === 'obligation' },
    { field: 'summaries', heading: t('console.queue.detail.summaries'), texts: payload.summaries, original: proposal.originalSummary, from: payload.summariesFrom ?? '', bleqqWording: true },
  ].filter((block) => Object.keys(block.texts).length > 0);
  return (
    <Panel title={t('console.queue.detail.whatItAdds')} data-proposal-record={proposal.kind}>
      <dl className={cn(FACTS, 'mb-3')}>
        <Fact field="key" label={t(payload.target === 'obligation' ? 'console.queue.field.obligation' : 'console.queue.field.instrument')}>
          {proposal.instrumentShortName === '' ? null : <span className="mr-2">{proposal.instrumentShortName}</span>}
          <span className="font-mono text-meta text-muted">{payload.key}</span>
          {proposal.instrumentShortName === '' ? <span className="block text-meta text-muted">{t('console.queue.detail.recordNotHeld')}</span> : null}
        </Fact>
      </dl>
      {blocks.map((block) => (
        <LanguageTextBlocks
          key={block.field}
          heading={block.heading}
          texts={block.original == null ? block.texts : { ...block.texts, [block.original.language]: block.original.text }}
          originalLanguage={block.from}
          marks={{ isMachine: true, bleqqWording: block.bleqqWording }}
          field={block.field}
        />
      ))}
      {footer}
    </Panel>
  );
}

function VocabularyChanges({ proposal, footer }: { proposal: ProposalRow; footer: ReactNode }) {
  const t = useT();
  const payload = vocabularyPayloadOf(proposal);
  const list = payload.list ?? payload.dimension ?? '';
  const values = useVocabularyValues(list, true, list !== '');
  const current = values.data?.find((row) => row.key === payload.key);
  return (
    <Panel title={t('console.queue.detail.whatChanges')} data-proposal-changes="">
      <dl className="grid grid-cols-1 gap-x-3.5 gap-y-2 md:grid-cols-[140px_1fr]">
        <dt className="text-meta text-muted">{t('console.queue.detail.vocabulary.list')}</dt>
        <dd className="m-0">{list === '' ? '' : listLabel(list, t)}</dd>
        <dt className="text-meta text-muted">{t('console.queue.detail.vocabulary.key')}</dt>
        <dd className="m-0 font-mono">{payload.key}</dd>
        {current !== undefined ? (
          <>
            <dt className="text-meta text-muted">{t('console.queue.detail.vocabulary.before')}</dt>
            <dd className="m-0">
              <SwatchPair>
                <PillRow pills={[presentVocabularyValue(list, current)]} />
              </SwatchPair>
            </dd>
          </>
        ) : null}
        {payload.labels !== undefined && Object.keys(payload.labels).length > 0 ? (
          <>
            <dt className="text-meta text-muted">{t('console.queue.detail.vocabulary.after')}</dt>
            <dd className="m-0">
              <SwatchPair>
                <PillRow pills={[presentVocabularyValue(list, { key: payload.key ?? '', kind: current?.kind ?? null, label: payload.labels.en ?? current?.label ?? '', extra: current?.extra ?? {} })]} />
              </SwatchPair>
            </dd>
          </>
        ) : null}
        {payload.into !== undefined && payload.into !== '' ? (
          <>
            <dt className="text-meta text-muted">{t('console.queue.detail.vocabulary.after')}</dt>
            <dd className="m-0">{t('console.queue.detail.vocabulary.mergeInto', { label: payload.into })}</dd>
          </>
        ) : null}
      </dl>
      {footer}
    </Panel>
  );
}

function DecisionPanel({ proposal }: { proposal: ProposalDetail }) {
  const t = useT();
  const ctx = useFormatContext();

  if (proposal.status === 'approved' || proposal.status === 'rejected') {
    const decision = decisionLine(proposal, (iso) => formatDateTime(iso, ctx), t);
    const correction = proposal.status === 'approved' ? agentCorrectionLine(proposal, t) : null;
    const note = decisionNoteLine(proposal, t);
    return (
      <Notice {...(proposal.status === 'approved' ? { 'data-proposal-applied': '' } : { 'data-proposal-rejected': '' })}>
        {decision}
        {correction !== null ? (
          <span className="mt-1 block" data-proposal-corrected-by-agent="">
            {correction}
          </span>
        ) : null}
        {note !== null ? <span className="mt-1 block">{note}</span> : null}
      </Notice>
    );
  }
  if (proposal.status === 'superseded') return null;

  if (proposal.isMine === true) {
    return (
      <Notice tone="bad" data-proposal-four-eyes="">
        <b>{t('console.queue.detail.fourEyes.title')}</b> {t('console.queue.detail.fourEyes.body')}
      </Notice>
    );
  }

  // Only an obligation version may be corrected (backend/apps/proposals/logic.py
  // `corrected`): a vocabulary row's label is wording a person writes, not a fact to
  // correct against a source, so those kinds offer a plain Approve and Reject instead.
  if (isObligationVersion(proposal.kind)) {
    return <ProposalCorrectionForm proposal={proposal} />;
  }
  return <SimpleDecisionActions proposal={proposal} />;
}

/** Approve or reject, no correction fields: the vocabulary kinds (PRO-01). */
function SimpleDecisionActions({ proposal }: { proposal: ProposalRow }) {
  const t = useT();
  const approve = useApproveProposal(proposal.id);
  const [rejecting, setRejecting] = useState(false);

  return (
    <div data-proposal-decision="">
      {approve.isError ? <ProblemAlert error={approve.error} /> : null}
      <ButtonBar>
        <Button variant="danger" disabled={approve.isPending} onClick={() => setRejecting(true)}>
          {t('common.reject')}
        </Button>
        <Button disabled={approve.isPending} onClick={() => approve.mutate({ note: '' })}>
          {t('console.queue.approve')}
        </Button>
      </ButtonBar>
      <p className="mt-1.5 text-right text-meta text-muted">{t('console.queue.approveHint')}</p>
      <RejectProposalDialog proposalId={proposal.id} open={rejecting} onClose={() => setRejecting(false)} />
    </div>
  );
}

export function ProposalDetailScreen({ proposalId }: { proposalId: string }) {
  const t = useT();
  const ctx = useFormatContext();
  const query = useProposal(proposalId);
  useDocumentTitle(query.data?.title);
  const forbidden = forbiddenFrom(query.error);

  if (query.isPending) return <LoadingState rows={3} />;
  if (forbidden !== null) return <RestrictedScreen {...forbidden} />;
  if (hasProblemCode(query.error, 'not_found')) {
    return <NotFoundScreen body={t('console.queue.detail.notFoundBody')} backHref="/console/queue" backLabel={t('console.queue.detail.back')} />;
  }
  if (query.isError) return <ErrorState title={t('console.queue.detail.errorTitle')} onRetry={() => void query.refetch()} />;

  const proposal = query.data;
  const pills = presentProposal(proposal, t);
  const source = <SourceSection proposal={proposal} />;

  return (
    <div data-proposal={proposal.id}>
      <BackLink href="/console/queue" label={t('console.queue.detail.back')} />
      <PillRow pills={pills} />
      <h1 className="mt-1.5 mb-1.5">{proposal.title}</h1>
      <p className="mb-4 text-meta text-muted">{t('console.queue.detail.proposedBy', { proposer: proposerLine(proposal, t), date: formatDateTime(proposal.createdAt, ctx) })}</p>
      {(proposal.riskFlags ?? []).length > 0 ? (
        <Notice tone="warn" data-proposal-flagged="">
          {t('console.queue.detail.flagged')}
        </Notice>
      ) : null}

      {isObligationVersion(proposal.kind) ? (
        <ObligationChanges proposal={proposal} footer={source} />
      ) : isVocabularyKind(proposal.kind) ? (
        <VocabularyChanges proposal={proposal} footer={source} />
      ) : proposal.kind === 'new_instrument' ? (
        <NewInstrumentFacts proposal={proposal} footer={source} />
      ) : proposal.kind === 'new_obligation' ? (
        <NewObligationFacts proposal={proposal} footer={source} />
      ) : proposal.kind === 'new_instrument_summary' ? (
        <NewSummaryFacts proposal={proposal} footer={source} />
      ) : proposal.kind === 'new_translations' ? (
        <NewTranslationsFacts proposal={proposal} footer={source} />
      ) : proposal.kind === 'new_provision' || proposal.kind === 'new_provision_version' ? (
        <NewProvisionFacts proposal={proposal} footer={source} />
      ) : (
        <Panel>{source}</Panel>
      )}

      <DecisionPanel proposal={proposal} />
    </div>
  );
}
