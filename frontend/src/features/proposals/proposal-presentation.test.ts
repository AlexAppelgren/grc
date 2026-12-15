import { AxiosError, AxiosHeaders } from 'axios';
import { describe, expect, it } from 'vitest';

import { createT, type Locale } from '@/shared/i18n';

import {
  agentCorrectionLine,
  bindingLabel,
  decisionLine,
  decisionNoteLine,
  fieldSourceLabel,
  fieldSourceRows,
  instrumentPayloadOf,
  isObligationVersion,
  isVocabularyKind,
  kindLabel,
  labelOfKey,
  languageTextLabel,
  languageTexts,
  newObligationPayloadOf,
  provisionPayloadOf,
  obligationPayloadOf,
  presentProposal,
  proposerLine,
  provisionsChange,
  refusalReason,
  scopeTermPills,
  selectionBlock,
  sourceLine,
  statusLabel,
  statusTone,
  targetLine,
  translationsPayloadOf,
  vocabularyPayloadOf,
} from './proposal-presentation';
import type { ProposalQueueRow } from './types';

const t = createT('en');
const langName = (code: string) => new Intl.DisplayNames(['en' satisfies Locale], { type: 'language' }).of(code) ?? code;

function row(overrides: Partial<ProposalQueueRow> = {}): ProposalQueueRow {
  return {
    id: 'p-1',
    kind: 'new_obligation_version',
    status: 'open',
    title: 'Add version 2',
    targetType: 'obligation',
    targetId: 'obl-1',
    changeId: null,
    payload: { summaries: { sv: 'Text' }, originalLanguage: 'sv' },
    fieldSources: { 'summaries.sv': 'https://example.test/' },
    scopeSuggestion: [],
    sourceLabel: 'Finansinspektionen, board decision',
    sourceUrl: 'https://example.test/',
    riskFlags: [],
    effectiveFrom: '2026-10-01',
    origin: 'agent',
    agentRunId: 'run-1',
    model: 'agent pipeline 0.4',
    proposedBy: null,
    proposedByAgent: { key: 'watch-sweeper', version: 1 },
    fromOrganisation: false,
    reviewedBy: null,
    reviewedByAgent: null,
    correctedBy: null,
    correctedByAgent: null,
    target: null,
    isMine: false,
    reviewedAt: null,
    rejectionCode: '',
    reviewNote: '',
    appliedAt: null,
    createdAt: '2026-09-16T07:12:00Z',
    ...overrides,
  } as ProposalQueueRow;
}

describe('kind and status', () => {
  it('reads every vocabulary and term kind as "Vocabulary", and the obligation kind as "New version"', () => {
    expect(kindLabel('new_obligation_version', t)).toBe('New version');
    for (const kind of ['vocabulary_create', 'vocabulary_relabel', 'vocabulary_retire', 'vocabulary_restore', 'vocabulary_merge', 'term_create', 'term_update']) {
      expect(kindLabel(kind, t)).toBe('Vocabulary');
    }
  });

  it('names each kind of new record by its own label', () => {
    expect(kindLabel('new_instrument', t)).toBe('New regulation');
    expect(kindLabel('new_obligation', t)).toBe('New obligation');
    expect(kindLabel('new_provision', t)).toBe('New provision');
    expect(kindLabel('new_provision_version', t)).toBe('New provision version');
    expect(kindLabel('new_instrument_summary', t)).toBe('New summary');
    expect(kindLabel('new_translations', t)).toBe('New translations');
  });

  it('falls back for a kind the catalog does not know, rather than throwing', () => {
    expect(kindLabel('something_new', t)).not.toBe('');
  });

  it('gives each status its own tone: open warning, approved positive, rejected and superseded information', () => {
    expect(statusTone('open')).toBe('warning');
    expect(statusTone('approved')).toBe('positive');
    expect(statusTone('rejected')).toBe('information');
    expect(statusTone('superseded')).toBe('information');
    expect(statusLabel('open', t)).toBe('Waiting');
    expect(statusLabel('approved', t)).toBe('Approved');
  });

  it('reads a status the catalog does not know as "Unknown" in the neutral information tone', () => {
    expect(statusLabel('withdrawn', t)).toBe('Unknown');
    expect(statusTone('withdrawn')).toBe('information');
  });
});

describe('presentProposal', () => {
  it('always carries a kind and a status pill, in that order', () => {
    const pills = presentProposal(row(), t);
    expect(pills.map((p) => p.key)).toEqual(['kind', 'status']);
    expect(pills[0]?.tone).toBe('notice');
  });

  it('adds a warning "Flagged" pill after the status when the screen flagged a text, and none otherwise', () => {
    const flagged = presentProposal(row({ riskFlags: ['embedded_instructions'], isMine: true }), t);
    expect(flagged.map((p) => p.key)).toEqual(['kind', 'status', 'flagged', 'yours']);
    expect(flagged[2]).toMatchObject({ label: 'Flagged', tone: 'warning' });
    expect(presentProposal(row({ riskFlags: [] }), t).some((p) => p.key === 'flagged')).toBe(false);
  });

  it('adds no "Flagged" pill when the row carries no risk flags at all', () => {
    expect(presentProposal(row({ riskFlags: undefined }), t).map((p) => p.key)).toEqual(['kind', 'status']);
  });

  it('adds a positive "Yours" pill last, only when the server says the reader filed it', () => {
    const mine = presentProposal(row({ isMine: true }), t);
    expect(mine.at(-1)).toMatchObject({ key: 'yours', label: 'Yours', tone: 'positive' });
    expect(presentProposal(row({ isMine: false, proposedBy: { id: 'u-1', name: 'Kari Nygaard' } }), t).some((p) => p.key === 'yours')).toBe(false);
  });
});

describe('proposerLine', () => {
  it('names the platform person when one proposed it', () => {
    expect(proposerLine(row({ proposedBy: { id: 'u-1', name: 'Kari Nygaard' } }), t)).toBe('Kari Nygaard');
  });

  it('names an agent by the model that drafted it', () => {
    expect(proposerLine(row({ model: 'agent pipeline 0.4' }), t)).toBe('agent pipeline 0.4');
  });

  it('uses the organisation phrase whenever the server says a bank made it, agent run or not', () => {
    expect(proposerLine(row({ fromOrganisation: true, agentRunId: 'run-1', model: 'agent pipeline 0.4' }), t)).toBe('A member of an organisation');
    expect(proposerLine(row({ fromOrganisation: true, agentRunId: null, model: '' }), t)).toBe('A member of an organisation');
  });

  it('names the agent run generically when it named no model', () => {
    expect(proposerLine(row({ model: '' }), t)).toBe('An agent run');
  });
});

describe('targetLine', () => {
  it('names the record by its own title and instrument, and nothing for a vocabulary change', () => {
    const target = { id: 'obl-1', title: 'Pay for research only under the permitted models', referenceLabel: 'Third-party payments', instrumentShortName: 'FFFS 2017:2' };
    expect(targetLine(row({ target }), t)).toBe('Pay for research only under the permitted models · FFFS 2017:2');
    expect(targetLine(row({ target: { ...target, title: '', instrumentShortName: '' } }), t)).toBe('Third-party payments');
    expect(targetLine(row({ target: null }), t)).toBeNull();
  });
});

describe('the decision', () => {
  const date = (iso: string) => iso.slice(0, 10);
  const agent = { key: 'library-confirmer', version: 1 };
  const person = { id: 'u-2', name: 'Kari Nygaard' };

  it('reads an agent\'s approval as machine-confirmed, naming the agent, and its note as the agent\'s', () => {
    const decided = row({ status: 'approved', appliedAt: '2026-09-17T10:14:00Z', reviewedAt: '2026-09-17T10:14:00Z', reviewedByAgent: agent, reviewNote: 'Matches the source.' });
    expect(decisionLine(decided, date, t)).toBe('Applied 2026-09-17 by the agent library-confirmer, machine-confirmed.');
    expect(decisionNoteLine(decided, t)).toBe("The agent's note: Matches the source.");
  });

  it('names the agent that corrected the payload as an agent, and nobody when none did', () => {
    expect(agentCorrectionLine(row({ status: 'approved', correctedByAgent: agent }), t)).toBe('The agent library-confirmer corrected the proposal before applying it.');
    expect(agentCorrectionLine(row({ status: 'approved', correctedBy: person }), t)).toBeNull();
  });

  it('names the agent that rejected it', () => {
    const decided = row({ status: 'rejected', reviewedAt: '2026-09-17T10:14:00Z', reviewedByAgent: agent, reviewNote: 'The source is a draft.' });
    expect(decisionLine(decided, date, t)).toBe('Rejected 2026-09-17 by the agent library-confirmer.');
    expect(decisionNoteLine(decided, t)).toBe("The agent's note: The source is a draft.");
  });

  it('names a person who decided it, and labels their note to the proposer', () => {
    const approved = row({ status: 'approved', appliedAt: '2026-09-17T10:14:00Z', reviewedBy: person, reviewNote: 'Checked.' });
    expect(decisionLine(approved, date, t)).toBe('Applied 2026-09-17 by Kari Nygaard.');
    expect(decisionNoteLine(approved, t)).toBe('Note to the proposer: Checked.');
    expect(decisionLine(row({ status: 'rejected', reviewedAt: '2026-09-17T10:14:00Z', reviewedBy: person }), date, t)).toBe('Rejected 2026-09-17 by Kari Nygaard.');
  });

  it('never interpolates an empty name when a decided row names nobody', () => {
    expect(decisionLine(row({ status: 'approved', appliedAt: '2026-09-17T10:14:00Z' }), date, t)).toBe('Applied 2026-09-17.');
    expect(decisionLine(row({ status: 'approved', appliedAt: '2026-09-17T10:14:00Z', reviewedBy: { id: 'u-2', name: '' } }), date, t)).toBe('Applied 2026-09-17.');
    expect(decisionLine(row({ status: 'rejected', reviewedAt: '2026-09-17T10:14:00Z' }), date, t)).toBe('Rejected 2026-09-17.');
  });

  it('says nothing while the proposal is open, and no note when there is none', () => {
    expect(decisionLine(row({ status: 'open' }), date, t)).toBeNull();
    expect(decisionNoteLine(row({ status: 'approved', reviewNote: '' }), t)).toBeNull();
  });
});

describe('sourceLine', () => {
  it('is null when the proposal names no source, and the sentence otherwise', () => {
    expect(sourceLine(row({ sourceLabel: '' }), t)).toBeNull();
    expect(sourceLine(row({ sourceLabel: 'FI board decision' }), t)).toBe('Source: FI board decision');
  });
});

describe('payload readers', () => {
  it('tells an obligation-version proposal from a vocabulary one by kind, not by payload shape', () => {
    expect(isObligationVersion('new_obligation_version')).toBe(true);
    expect(isObligationVersion('vocabulary_create')).toBe(false);
    expect(isVocabularyKind('vocabulary_relabel')).toBe(true);
    expect(isVocabularyKind('new_obligation_version')).toBe(false);
    expect(isVocabularyKind('new_obligation')).toBe(false);
    expect(isVocabularyKind('term_update')).toBe(true);
  });

  it('reads the obligation-version payload only when it carries summaries', () => {
    expect(obligationPayloadOf(row())?.originalLanguage).toBe('sv');
    expect(obligationPayloadOf(row({ payload: { list: 'flag', key: 'ai' } }))).toBeNull();
    expect(obligationPayloadOf(row({ payload: { summaries: null } }))).toBeNull();
    expect(obligationPayloadOf(row({ payload: undefined }))).toBeNull();
  });

  it('reads a vocabulary payload as-is, and as empty when the row names none', () => {
    expect(vocabularyPayloadOf(row({ payload: undefined }))).toEqual({});
  });

  it('reads a vocabulary payload as-is', () => {
    expect(vocabularyPayloadOf(row({ payload: { list: 'flag', key: 'ai', labels: { en: 'AI' } } })).key).toBe('ai');
  });
});

describe('approving many', () => {
  it('lets an open, single, unflagged proposal of someone else be selected, and says why any other cannot', () => {
    expect(selectionBlock(row({ status: 'open', isBatch: false, isMine: false, riskFlags: [] }), t)).toBeNull();
    expect(selectionBlock(row({ status: 'open', riskFlags: undefined }), t)).toBeNull();
    expect(selectionBlock(row({ status: 'approved' }), t)).toBe('Already decided.');
    expect(selectionBlock(row({ isBatch: true }), t)).toBe('A batch is decided row by row on its own screen.');
    expect(selectionBlock(row({ isMine: true }), t)).toBe('Yours: someone else approves it.');
    expect(selectionBlock(row({ riskFlags: ['embedded_instructions'] }), t)).toBe('Flagged: open it and read it before you approve it.');
  });

  it("says why one approval was refused by the server's code, and its own sentence otherwise", () => {
    const refused = (status: number, data: unknown) =>
      new AxiosError('refused', String(status), undefined, undefined, { status, statusText: '', headers: {}, config: { headers: new AxiosHeaders() }, data });
    expect(refusalReason(refused(403, { code: 'step_up_required', detail: 'Confirm with your passkey.' }), t)).toBe('You did not confirm by signing in again, so this one and the rest are still waiting.');
    expect(refusalReason(refused(409, { code: 'four_eyes_violation', detail: 'A second person has to approve this.' }), t)).toBe('A second person has to approve this.');
    expect(refusalReason(refused(409, { code: 'invalid_transition', detail: 'This proposal was already decided.' }), t)).toBe('That step cannot be taken from where this stands now. Reload to see where it stands. The server’s answer: “This proposal was already decided.”');
    expect(refusalReason(refused(409, { code: 'not_open' }), t)).toBe('Something went wrong. Try again.');
    expect(refusalReason(new AxiosError('offline'), t)).toBe('The server could not be reached. Check your connection and try again.');
    expect(refusalReason(new Error('boom'), t)).toBe('Something went wrong. Try again.');
  });
});

describe("a new record's payload", () => {
  it('reads a new instrument or obligation only under its own kind and only with its titles', () => {
    const titled = { key: 'k', titles: { en: 'A title' }, instrument: 'celex-1' };
    expect(instrumentPayloadOf(row({ kind: 'new_instrument', payload: titled }))?.key).toBe('k');
    expect(instrumentPayloadOf(row({ kind: 'new_obligation', payload: titled }))).toBeNull();
    expect(instrumentPayloadOf(row({ kind: 'new_instrument', payload: { key: 'k', titles: null } }))).toBeNull();
    expect(instrumentPayloadOf(row({ kind: 'new_instrument', payload: undefined }))).toBeNull();
    expect(newObligationPayloadOf(row({ kind: 'new_obligation', payload: titled }))?.instrument).toBe('celex-1');
    expect(newObligationPayloadOf(row({ kind: 'new_instrument', payload: titled }))).toBeNull();
  });

  it("reads a record's translations only under their own kind, a part the payload leaves out as none", () => {
    const translated = { target: 'obligation', key: 'obl-1', titles: { sv: 'Titel' }, titlesFrom: 'en' };
    expect(translationsPayloadOf(row({ kind: 'new_translations', payload: translated }))).toEqual({ ...translated, summaries: {} });
    expect(translationsPayloadOf(row({ kind: 'new_obligation', payload: translated }))).toBeNull();
    expect(translationsPayloadOf(row({ kind: 'new_translations', payload: undefined }))).toBeNull();
  });

  it('lists the texts original first, then the rest alphabetically, marking machine translations only when the payload says so', () => {
    const texts = { sv: 'Titel', en: 'Title', da: 'Titel' };
    expect(languageTexts(texts, 'sv', { isMachine: true })).toEqual([
      { language: 'sv', text: 'Titel', mark: 'original' },
      { language: 'da', text: 'Titel', mark: 'machine' },
      { language: 'en', text: 'Title', mark: 'machine' },
    ]);
    expect(languageTexts(texts, 'en').map((text) => [text.language, text.mark])).toEqual([
      ['en', 'original'],
      ['da', 'none'],
      ['sv', 'none'],
    ]);
  });

  it("marks the authority's own second language official, never machine, and lists it before the machine translations", () => {
    const texts = { en: 'The credit institution must…', fi: 'Luottolaitoksen on…', sv: 'Kreditinstitutet ska…' };
    expect(languageTexts(texts, 'fi', { isMachine: true, officialLanguages: ['sv'] }).map((text) => [text.language, text.mark])).toEqual([
      ['fi', 'original'],
      ['sv', 'official'],
      ['en', 'machine'],
    ]);
  });

  it("never calls bleqq's own wording the original, though it still comes first", () => {
    const texts = { sv: 'Sammanfattning', en: 'Summary' };
    expect(languageTexts(texts, 'en', { isMachine: true, bleqqWording: true }).map((text) => [text.language, text.mark])).toEqual([
      ['en', 'none'],
      ['sv', 'machine'],
    ]);
  });

  it('labels each text by its language and what it is, in the reader language', () => {
    expect(languageTextLabel('original', 'Swedish', t)).toBe('Swedish (original)');
    expect(languageTextLabel('official', 'Swedish', t)).toBe('Swedish (official text)');
    expect(languageTextLabel('machine', 'English', t)).toBe('English (machine translation)');
    expect(languageTextLabel('none', 'English', t)).toBe('English');
    expect(languageTextLabel('official', 'svenska', createT('sv'))).toBe('svenska (officiell språkversion)');
    expect(languageTextLabel('machine', 'engelska', createT('sv'))).toBe('engelska (maskinöversättning)');
  });

  it("reads a provision's payload for its two kinds only, and only with its texts", () => {
    const payload = { texts: { sv: 'Text.' }, originalLanguage: 'sv' };
    expect(provisionPayloadOf({ kind: 'new_provision', payload })).toEqual(payload);
    expect(provisionPayloadOf({ kind: 'new_provision_version', payload })).toEqual(payload);
    expect(provisionPayloadOf({ kind: 'new_obligation', payload })).toBeNull();
    expect(provisionPayloadOf({ kind: 'new_provision', payload: { originalLanguage: 'sv' } })).toBeNull();
    expect(provisionPayloadOf({ kind: 'new_provision' })).toBeNull();
  });

  it('labels a key from the rows of its list, and leaves the key while the list is loading or lacks it', () => {
    const rows = [{ key: 'eu_regulation', label: 'EU regulation' }];
    expect(labelOfKey(rows, 'eu_regulation')).toBe('EU regulation');
    expect(labelOfKey(rows, 'act')).toBe('act');
    expect(labelOfKey(undefined, 'act')).toBe('act');
  });

  it('says whether a new instrument binds, or that its level decides', () => {
    expect(bindingLabel(true, t)).toBe('Binding');
    expect(bindingLabel(false, t)).toBe('Not binding');
    expect(bindingLabel(null, t)).toBe('As its level sets it');
    expect(bindingLabel(undefined, t)).toBe('As its level sets it');
  });
});

describe('field sources', () => {
  it('labels each field a reviewer can trace: text per language, the effective date, the scope', () => {
    expect(fieldSourceLabel('summaries.en', langName, t)).toBe('Text (English)');
    expect(fieldSourceLabel('effectiveFrom', langName, t)).toBe('Effective date');
    expect(fieldSourceLabel('terms', langName, t)).toBe('Scope');
  });

  it('orders rows text first, then the effective date, then scope, whatever order the API answered them in', () => {
    const rows = fieldSourceRows({ terms: 'u3', effectiveFrom: 'u2', 'summaries.sv': 'u1a', 'summaries.en': 'u1b' });
    expect(rows.map((r) => r.field)).toEqual(['summaries.en', 'summaries.sv', 'effectiveFrom', 'terms']);
  });

  it('puts a field outside the known order after scope, alphabetically among its kind', () => {
    const rows = fieldSourceRows({ title: 'u5', terms: 'u3', body: 'u4', 'summaries.sv': 'u1' });
    expect(rows).toEqual([
      { field: 'summaries.sv', url: 'u1' },
      { field: 'terms', url: 'u3' },
      { field: 'body', url: 'u4' },
      { field: 'title', url: 'u5' },
    ]);
  });

  it('reads a field name it does not know as itself, rather than guessing', () => {
    expect(fieldSourceLabel('title', langName, t)).toBe('title');
    expect(fieldSourceLabel('labels.en', langName, t)).toBe('labels.en');
  });

  it("names every fact a new instrument sources in words, its title per language", () => {
    const fields = ['titles.sv', 'shortName', 'officialRef', 'eliUri', 'level', 'binding', 'jurisdiction', 'authority', 'regime', 'inForceFrom', 'inForceTo', 'implementsNote'];
    expect(fields.map((field) => fieldSourceLabel(field, langName, t))).toEqual([
      'Title (Swedish)',
      'Short name',
      'Official reference',
      'ELI',
      'Level',
      'Binding',
      'Jurisdiction',
      'Authority',
      'Regime',
      'In force from',
      'In force until',
      'Implements',
    ]);
  });

  it("names every fact a new obligation or provision sources in words, its texts per language", () => {
    const fields = ['instrument', 'parent', 'sortOrder', 'titles.en', 'summaries.en', 'texts.fi', 'refLabel', 'heading', 'provisionKind', 'dutyType', 'effectiveFrom', 'terms', 'obligations'];
    expect(fields.map((field) => fieldSourceLabel(field, langName, t))).toEqual([
      'Regulation',
      'Parent provision',
      'Place under its parent',
      'Title (English)',
      'Text (English)',
      'Legal text (Finnish)',
      'Reference',
      'Heading',
      'Provision kind',
      'Duty type',
      'Effective date',
      'Scope',
      'Obligations it ties to',
    ]);
  });

  it("orders a new record's sources the same way whatever order the API answered them in", () => {
    const sources = { terms: 'u', effectiveFrom: 'u', dutyType: 'u', refLabel: 'u', 'summaries.sv': 'u', 'summaries.en': 'u', 'titles.en': 'u', instrument: 'u', regime: 'u', inForceTo: 'u' };
    expect(fieldSourceRows(sources).map((r) => r.field)).toEqual([
      'instrument',
      'titles.en',
      'summaries.en',
      'summaries.sv',
      'refLabel',
      'regime',
      'dutyType',
      'effectiveFrom',
      'inForceTo',
      'terms',
    ]);
  });
});

describe("a version's cited provisions", () => {
  it('names the source of the provisions a version cites in words', () => {
    expect(fieldSourceLabel('provisions', langName, t)).toBe('Provisions it cites');
  });

  it('tells a version that leaves them alone from one that keeps them and one that changes them', () => {
    const added = [{ key: 'dk-bek-2021-2018/013', referenceLabel: '§ 13' }];
    expect(provisionsChange({ payload: { summaries: {} }, provisionsAdded: [], provisionsRemoved: [] })).toBe('untouched');
    expect(provisionsChange({ payload: { provisions: ['dk-bek-2021-2018/012'] }, provisionsAdded: [], provisionsRemoved: [] })).toBe('same');
    expect(provisionsChange({ payload: { provisions: ['dk-bek-2021-2018/013'] }, provisionsAdded: added, provisionsRemoved: [] })).toBe('changed');
  });
});

describe('scopeTermPills', () => {
  it('is one brand pill per ref, in order, labelled through the resolver given to it', () => {
    const pills = scopeTermPills(['service_type:advice', 'client_category:retail'], (ref) => ref.split(':')[1] ?? ref);
    expect(pills).toEqual([
      { key: 'term:service_type:advice', label: 'advice', tone: 'brand', order: 0 },
      { key: 'term:client_category:retail', label: 'retail', tone: 'brand', order: 1 },
    ]);
  });
});
