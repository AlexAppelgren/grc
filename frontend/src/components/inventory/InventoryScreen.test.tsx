import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import type { ReactNode } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { LocaleProvider } from '@/shared/i18n/LocaleProvider';
import { PermissionsProvider } from '@/shared/navigation/require-permission';
import { installAdapter, queryWrapper, resetApiForTests, type Answer, type Sent } from '@/shared/testing/api-adapter';

import { InstrumentRow } from './InstrumentRow';
import { InventoryScreen, beyondThePage, filtersFrom, groupFrom, groupedQueryOf, instrumentQueryOf, instrumentSearchOf, isNarrowed, queryOf, searchOf, searchRequestOf, selectedInView } from './InventoryScreen';
import { ObligationRow, factsOf, metaOf, pillsOf } from './ObligationRow';
import type { Instrument, Obligation } from '@/features/library/types';
import type { SearchHit } from '@/features/search/types';
import { createT } from '@/shared/i18n';
import { defaultFormatContext } from '@/shared/utils/format';

/** A tagging batch sent with `dryRun`: the preview, which tags nothing. */
const isDryRun = (sent: Sent): boolean => (sent.params as { dryRun?: boolean } | null)?.dryRun === true;

// /inventory (design/screens/tenant-inventory.html): the URL carries keys,
// the row carries the pill contract, a row outside the footprint is dashed
// and says why, and every state the card names renders.

const nav = { search: '', replace: vi.fn() };

vi.mock('next/navigation', () => ({
  usePathname: () => '/inventory',
  useRouter: () => ({ replace: nav.replace, push: vi.fn() }),
  useSearchParams: () => new URLSearchParams(nav.search),
}));

const t = createT('en');

const research: Obligation = {
  id: 'ob-1',
  stableKey: 'obl-research-payments',
  refLabel: 'Third-party payments',
  title: { text: 'Pay for third-party research only under the permitted models', language: 'en', isOriginal: true, isMachine: false },
  instrument: { id: 'in-1', key: 'fffs-2017-2', shortName: 'FFFS 2017:2' },
  bindingLevel: { key: 'regulation', kind: null, label: 'FI regulation' },
  binding: true,
  dutyType: { key: 'conduct', kind: null, label: 'Conduct' },
  tags: [{ key: 'research', kind: null, label: 'Research' }],
  scope: [
    { dimension: { key: 'service_type', kind: null, label: 'Service' }, terms: [{ key: 'advice', kind: null, label: 'Advice' }, { key: 'portfolio_management', kind: null, label: 'Portfolio management' }], allSelected: false },
    { dimension: { key: 'channel', kind: null, label: 'Channel' }, terms: [], allSelected: false },
  ],
  version: { versionNumber: 1, effectiveFrom: { date: '2018-01-03', precision: 'day' }, approvedAt: null, verifiedOrigin: '', confirmedByAgent: null, proposedByAgent: null },
  upcomingVersion: { versionNumber: 2, effectiveFrom: { date: '2026-10-01', precision: 'day' }, approvedAt: null, verifiedOrigin: '', confirmedByAgent: null, proposedByAgent: null },
  jurisdiction: { key: 'se', kind: 'country', label: 'Sweden' },
  inFootprint: true,
  outsideReason: [],
  lastVerifiedAt: '2026-06-30',
  verifiedBy: null,
  openChangeCount: 1,
  tenantTags: [{ key: 'custody', kind: null, label: 'Custody' }],
  privateToUs: false,
  complianceStatus: null,
  applicability: 'under_assessment',
  firstLineOwner: null,
  ownerTeam: null,
};

const adviceOnly: Obligation = {
  ...research,
  id: 'ob-2',
  stableKey: 'obl-suitability-statement',
  refLabel: '9 kap.',
  title: { text: 'Give the retail client a suitability statement before an advised trade', language: 'en', isOriginal: false, isMachine: true },
  instrument: { id: 'in-2', key: 'sfs-2007-528', shortName: 'LVM' },
  binding: false,
  tags: [],
  version: null,
  upcomingVersion: null,
  inFootprint: false,
  outsideReason: [{ dimension: { key: 'service_type', kind: null, label: 'Service' }, terms: [{ key: 'advice', kind: null, label: 'Advice' }] }],
  lastVerifiedAt: null,
  openChangeCount: 0,
  tenantTags: [],
  complianceStatus: { key: 'gap', kind: 'gap', label: 'Gap' },
};

function renderIn(node: ReactNode, permissions: readonly string[] = ['library.read']) {
  const { wrapper } = queryWrapper();
  const Wrapper = wrapper as (props: { children: ReactNode }) => ReactNode;
  return render(
    <Wrapper>
      <PermissionsProvider permissions={permissions}>
        <LocaleProvider locale="en">{node}</LocaleProvider>
      </PermissionsProvider>
    </Wrapper>,
  );
}

const fffs: Instrument = {
  id: 'in-1',
  stableKey: 'fffs-2017-2',
  shortName: 'FFFS 2017:2',
  name: { text: 'FFFS 2017:2 om värdepappersrörelse', language: 'sv', isOriginal: true, isMachine: false },
  level: { key: 'authority_regulation', kind: null, label: 'Supervisory regulation' },
  binding: true,
  jurisdiction: { key: 'se', kind: 'country', label: 'Sweden' },
  authority: { key: 'fi', name: 'Finansinspektionen', shortName: 'FI', url: 'https://www.fi.se/' },
  regime: { key: 'securities', kind: null, label: 'Securities' },
  officialRef: 'FFFS 2017:2',
  inForceFrom: { date: '2018-01-03', precision: 'day' },
  inForceTo: null,
  implementsNote: 'MiFID II delegated directive (EU) 2017/593',
  obligationCount: 2,
  inFootprint: true,
  privateToUs: false,
  lastVerifiedAt: '2026-06-30',
  sourceUrl: 'https://www.fi.se/en/published/regulations/2017/fffs-20172/',
  counts: { inLibrary: 3, inScope: 2, undecided: 1, openGaps: 1 },
};

const regimes = [
  { dimension: { key: 'regime' }, key: 'securities', kind: null, label: 'Securities' },
  { dimension: { key: 'regime' }, key: 'insurance', kind: null, label: 'Insurance' },
];
const services = [
  { dimension: { key: 'service_type' }, key: 'advice', kind: null, label: 'Advice' },
  { dimension: { key: 'service_type' }, key: 'custody', kind: null, label: 'Custody' },
];
/**
 * The bank's regulatory scope: securities only; services restrict nothing, so every one is offered.
 * It operates in Sweden and Denmark, watches Norway and does not follow Finland.
 */
const footprint = {
  dimensions: [
    { dimension: { key: 'regime', kind: null, label: 'Regime' }, restrictsFootprint: true, terms: [{ key: 'securities', kind: null, label: 'Securities' }], allSelected: false },
    { dimension: { key: 'service_type', kind: null, label: 'Service' }, restrictsFootprint: true, terms: [], allSelected: false },
    {
      dimension: { key: 'jurisdiction', kind: null, label: 'Jurisdiction' },
      restrictsFootprint: true,
      terms: [
        { key: 'se', kind: null, label: 'Sweden' },
        { key: 'dk', kind: null, label: 'Denmark' },
      ],
      allSelected: false,
    },
  ],
  pendingRequest: null,
  markets: [
    { jurisdiction: { key: 'se', kind: 'country', label: 'Sweden' }, level: 'operating' },
    { jurisdiction: { key: 'dk', kind: 'country', label: 'Denmark' }, level: 'operating' },
    { jurisdiction: { key: 'no', kind: 'country', label: 'Norway' }, level: 'watching' },
    { jurisdiction: { key: 'fi', kind: 'country', label: 'Finland' }, level: 'not_followed' },
  ],
};
/** The library's jurisdictions in its own order: the Union, the Nordics and the standards bodies. */
const jurisdictions = [
  { key: 'eu', kind: 'supranational', label: 'European Union', parentKey: null, defaultLanguage: { key: 'en', kind: null, label: 'English' } },
  { key: 'se', kind: 'country', label: 'Sweden', parentKey: 'eu', defaultLanguage: { key: 'sv', kind: null, label: 'Svenska' } },
  { key: 'dk', kind: 'country', label: 'Denmark', parentKey: 'eu', defaultLanguage: { key: 'da', kind: null, label: 'Dansk' } },
  { key: 'no', kind: 'country', label: 'Norway', parentKey: 'eu', defaultLanguage: { key: 'nb', kind: null, label: 'Norsk bokmål' } },
  { key: 'fi', kind: 'country', label: 'Finland', parentKey: 'eu', defaultLanguage: { key: 'fi', kind: null, label: 'Suomi' } },
  { key: 'intl', kind: 'international', label: 'International', parentKey: null, defaultLanguage: { key: 'en', kind: null, label: 'English' } },
];

const obligationHit: SearchHit = {
  type: 'obligation',
  id: 'ob-1',
  title: 'Assess appropriateness before non-advised trades',
  snippet: 'Before providing a non-advised service, the institution warns when the appropriateness test fails.',
  matchKind: 'both',
  score: 0.9,
  instrumentShortName: 'LVM',
  binding: true,
  validFrom: '2026-01-01',
  validTo: null,
  versionNo: 1,
  urgency: null,
};
const provisionHit: SearchHit = { ...obligationHit, type: 'provision', id: 'prov-1', title: '9 kap. Protection of clients', matchKind: 'keyword', versionNo: null, validFrom: null };

/** Opens the Filters sheet and answers the dialog. */
async function openFilters() {
  fireEvent.click(await screen.findByRole('button', { name: 'Filters' }));
  return screen.findByRole('dialog', { name: 'Filters' });
}

/**
 * The server: /me for the format context, the taxonomy and vocabulary reads for the filters, and the page.
 * `outsidePage` answers the instrument reads that lift the footprint filter; by default the same page.
 */
function serve(
  page: { items: Obligation[]; total: number } | 'error',
  instrumentPage: { items: Instrument[]; total: number } = { items: [fffs], total: 1 },
  outsidePage: { items: Instrument[]; total: number } = instrumentPage,
  hits: SearchHit[] = [],
  searched: Answer = { status: 200, data: instrumentPage },
) {
  return installAdapter((sent) => {
    if (sent.path === '/api/v1/search') return { status: 200, data: { items: hits, asOf: '2026-09-25' } };
    if (sent.path === '/api/v1/instruments/search') return searched;
    if (sent.path === '/api/v1/tenant/footprint') return { status: 200, data: footprint };
    if (sent.path === '/api/v1/reference/jurisdictions') return { status: 200, data: jurisdictions };
    if (sent.path === '/api/v1/obligations') return page === 'error' ? { status: 500 } : { status: 200, data: page };
    if (sent.path === '/api/v1/instruments') {
      const outside = (sent.params as { footprint?: string } | null)?.footprint === 'all';
      return { status: 200, data: outside ? outsidePage : instrumentPage };
    }
    if (sent.path === '/api/v1/me') return { status: 200, data: { user: { id: 'u1', name: 'Sara', locale: 'en' }, tenant: { timezone: 'Europe/Stockholm' }, permissions: [], enrolmentPending: false } };
    if (sent.path === '/api/v1/taxonomy/terms') {
      const items = (sent.params as { dimension?: string } | null)?.dimension === 'service_type' ? services : regimes;
      return { status: 200, data: { items, total: items.length } };
    }
    return { status: 200, data: [{ key: 'conduct', kind: null, label: 'Conduct', labels: { en: 'Conduct' }, usageNote: '', sortOrder: 1, active: true, isSystem: true, isDefault: true, usageCount: 2, extra: {} }] };
  });
}

describe('inventory filters in the URL', () => {
  it('reads keys and a plain date, and writes them back without the ones that are not set', () => {
    expect(filtersFrom(new URLSearchParams('instrument=fffs-2017-2&regime=securities&service=advice&dutyType=conduct&asOf=2026-09-16&scope=all'))).toEqual({
      instrument: 'fffs-2017-2',
      regime: 'securities',
      service: 'advice',
      dutyType: 'conduct',
      asOf: '2026-09-16',
      scope: 'all',
      jurisdiction: [],
      tenantTag: '',
      applicability: '',
      complianceStatus: '',
      owner: '',
      ownerTeam: '',
    });
    expect(filtersFrom(new URLSearchParams(''))).toEqual({
      instrument: '',
      regime: '',
      service: '',
      dutyType: '',
      asOf: '',
      scope: 'in',
      jurisdiction: [],
      tenantTag: '',
      applicability: '',
      complianceStatus: '',
      owner: '',
      ownerTeam: '',
    });
    // Anything but one of the three values leaves the footprint filter on.
    expect(filtersFrom(new URLSearchParams('scope=outside')).scope).toBe('in');
    expect(filtersFrom(new URLSearchParams('scope=watched')).scope).toBe('watched');
    expect(
      searchOf('regulation', { instrument: 'fffs-2017-2', regime: 'securities', service: 'advice', dutyType: 'conduct', asOf: '2026-09-16', scope: 'all' }),
    ).toBe('instrument=fffs-2017-2&regime=securities&service=advice&dutyType=conduct&asOf=2026-09-16&scope=all');
    expect(searchOf('regulation', { instrument: '', regime: '', service: '', dutyType: '', asOf: '', scope: 'in' })).toBe('');
    // Group by None rides in the same URL, as its own key; by regulation is the default and writes nothing.
    expect(searchOf('none', { instrument: '', regime: '', service: '', dutyType: '', asOf: '', scope: 'in' })).toBe('group=none');
    expect(groupFrom(new URLSearchParams('group=none'))).toBe('none');
    expect(groupFrom(new URLSearchParams('group=other'))).toBe('regulation');
    expect(groupFrom(new URLSearchParams('tab=instruments'))).toBe('regulation');
  });

  it('asks for regulations by their own filters and the obligation filters, and for the rows under one without the regime', () => {
    const filters = filtersFrom(
      new URLSearchParams('instrument=fffs-2017-2&regime=securities&service=advice&dutyType=conduct&asOf=2026-09-16&scope=all&jurisdiction=se&tenantTag=custody&applicability=applies&complianceStatus=gap&owner=u-7&ownerTeam=retail'),
    );
    expect(instrumentQueryOf(filters, 'FFFS')).toEqual({
      instrument: 'fffs-2017-2',
      regime: 'securities',
      term: ['service_type:advice'],
      q: 'FFFS',
      jurisdiction: ['se'],
      footprint: 'all',
      dutyType: 'conduct',
      tenantTag: ['custody'],
      applicability: 'applies',
      complianceStatus: 'gap',
      owner: 'u-7',
      ownerTeam: 'retail',
    });
    // "As of" dates the obligation rows only; the regime chose the regulation, so its rows are the ones its count counted.
    expect(groupedQueryOf(filters)).toEqual({
      term: ['service_type:advice'],
      jurisdiction: ['se'],
      asOf: '2026-09-16',
      footprint: 'all',
      dutyType: 'conduct',
      tenantTag: ['custody'],
      applicability: 'applies',
      complianceStatus: 'gap',
      owner: 'u-7',
      ownerTeam: 'retail',
    });
    expect(instrumentQueryOf(filtersFrom(new URLSearchParams('')))).toEqual({});
    // A holder of search.use searches the obligations too, in a body, as of the date in view.
    expect(instrumentSearchOf(filters, 'nudging')).toEqual({ ...instrumentQueryOf(filters, 'nudging'), footprint: 'all', asOf: '2026-09-16' });
    expect(instrumentSearchOf(filtersFrom(new URLSearchParams('')), 'nudging')).toEqual({ q: 'nudging', footprint: 'in' });
    // The regulation's page keeps the scope, the date and, in the bank's scope, the answer; nothing else an obligation has.
    expect(beyondThePage(filtersFrom(new URLSearchParams('regime=securities&jurisdiction=se&asOf=2026-09-16&applicability=applies')))).toBe(false);
    expect(beyondThePage(filtersFrom(new URLSearchParams('scope=all&applicability=applies')))).toBe(true);
    expect(beyondThePage(filtersFrom(new URLSearchParams('dutyType=conduct')))).toBe(true);
    expect(beyondThePage(filtersFrom(new URLSearchParams('ownerTeam=retail')))).toBe(true);
  });

  it('turns a scope filter into a dimension:key term and leaves the rest of the query out', () => {
    expect(queryOf({ instrument: '', regime: 'securities', service: 'advice', dutyType: 'conduct', asOf: '2026-09-16', scope: 'all' })).toEqual({
      term: ['regime:securities', 'service_type:advice'],
      dutyType: 'conduct',
      asOf: '2026-09-16',
      footprint: 'all',
    });
    expect(queryOf({ instrument: 'fffs-2017-2', regime: '', service: '', dutyType: '', asOf: '', scope: 'in' })).toEqual({ instrument: 'fffs-2017-2' });
    expect(queryOf({ instrument: '', regime: '', service: 'advice', dutyType: '', asOf: '', scope: 'in' })).toEqual({ term: ['service_type:advice'] });
    expect(queryOf({ instrument: '', regime: '', service: '', dutyType: '', asOf: '', scope: 'in' })).toEqual({});
    expect(isNarrowed({ instrument: '', regime: '', service: '', dutyType: '', asOf: '', scope: 'all' })).toBe(false);
    expect(isNarrowed({ instrument: '', regime: '', service: '', dutyType: '', asOf: '2026-09-16', scope: 'in' })).toBe(true);
    expect(isNarrowed({ instrument: '', regime: '', service: '', dutyType: 'conduct', asOf: '', scope: 'in' })).toBe(true);
    expect(isNarrowed({ instrument: '', regime: 'securities', service: '', dutyType: '', asOf: '', scope: 'in' })).toBe(true);
    expect(isNarrowed({ instrument: '', regime: '', service: 'advice', dutyType: '', asOf: '', scope: 'in' })).toBe(true);
    expect(isNarrowed({ instrument: 'fffs-2017-2', regime: '', service: '', dutyType: '', asOf: '', scope: 'in' })).toBe(true);
  });

  it('carries any number of countries as repeated keys, into the list, the search and the URL', () => {
    const filters = filtersFrom(new URLSearchParams('jurisdiction=se&jurisdiction=no'));
    expect(filters.jurisdiction).toEqual(['se', 'no']);
    expect(searchOf('regulation', filters)).toBe('jurisdiction=se&jurisdiction=no');
    expect(queryOf(filters)).toEqual({ jurisdiction: ['se', 'no'] });
    expect(isNarrowed(filters)).toBe(true);
    expect(searchRequestOf(filters, 'aml').filters).toEqual({ footprint: 'in', jurisdiction: ['se', 'no'] });
    // None chosen sends nothing, so an empty list never reaches a route that refuses one.
    expect(searchRequestOf(filtersFrom(new URLSearchParams('')), 'aml').filters).toEqual({ footprint: 'in' });
    expect(queryOf(filtersFrom(new URLSearchParams('')))).toEqual({});
  });
});

describe('ObligationRow', () => {
  beforeEach(() => {
    resetApiForTests();
    nav.search = '';
    nav.replace.mockReset();
  });

  it('reads the row into the pill contract: the instrument, the level kind, the tags, and the counted open changes', () => {
    expect(factsOf(research)).toEqual({
      instrument: { key: 'fffs-2017-2', label: 'FFFS 2017:2' },
      binding: true,
      levelKind: null,
      openChangeCount: 1,
      libraryTags: [{ key: 'research', kind: null, label: 'Research' }],
      tenantTags: [{ key: 'custody', kind: null, label: 'Custody' }],
      privateToUs: false,
    });
    expect(factsOf(adviceOnly)).toMatchObject({ binding: false, tenantTags: [] });
    expect(factsOf(adviceOnly)).not.toHaveProperty('changeWaitingForApproval');
  });

  it('puts the scope terms, the version coming next and the verified date in the meta line', () => {
    expect(metaOf(research, t, defaultFormatContext)).toEqual(['Advice, Portfolio management', 'Version 2, from 1 Oct 2026', 'Verified 30 Jun 2026']);
  });

  it('labels a row whose wording in force agents confirmed, where the verified date would read, until a named person re-verifies it later', () => {
    const byAgents: Obligation = {
      ...research,
      upcomingVersion: null,
      version: {
        versionNumber: 2,
        effectiveFrom: null,
        approvedAt: '2026-08-17T14:02:11Z',
        verifiedOrigin: 'agent',
        confirmedByAgent: { id: 'a2', key: 'library-confirmer' },
        proposedByAgent: { id: 'a1', key: 'watch-sweeper' },
      },
    };
    const machine = 'Machine-confirmed 17 Aug 2026: proposed by watch-sweeper, confirmed by library-confirmer';
    expect(metaOf(byAgents, t, defaultFormatContext)).toEqual(['Advice, Portfolio management', machine]);
    // A later stamp nobody signed never vouches for wording no person has seen.
    expect(metaOf({ ...byAgents, lastVerifiedAt: '2026-08-20T09:00:00Z', verifiedBy: null }, t, defaultFormatContext)).toEqual(['Advice, Portfolio management', machine]);
    expect(metaOf({ ...byAgents, lastVerifiedAt: '2026-08-20T09:00:00Z', verifiedBy: { id: 'u1', name: 'Ida Holm' } }, t, defaultFormatContext)).toEqual([
      'Advice, Portfolio management',
      'Verified 20 Aug 2026',
    ]);
  });

  it('names the terms that put a row outside the footprint, and leaves out what the row does not carry', () => {
    expect(metaOf(adviceOnly, t, defaultFormatContext)).toEqual(['Advice, Portfolio management', 'Outside our scope: Advice']);
  });

  it('names the market a row comes from under "Markets we watch", in place of the outside reason', () => {
    const danish: Obligation = { ...adviceOnly, jurisdiction: { key: 'dk', kind: 'country', label: 'Denmark' } };
    expect(metaOf(danish, t, defaultFormatContext, true)).toEqual(['Advice, Portfolio management', 'Market we watch: Denmark']);
  });

  it('renders a watched-market row undashed, with its market as meta text and no new pill', async () => {
    serve({ items: [], total: 0 });
    const danish: Obligation = { ...adviceOnly, jurisdiction: { key: 'dk', kind: 'country', label: 'Denmark' } };
    renderIn(<ObligationRow obligation={danish} watched />);
    const row = await screen.findByRole('link');
    expect(row).not.toHaveAttribute('data-outside-footprint');
    expect(row).toHaveAttribute('data-watched-market', 'dk');
    expect(row.className).not.toContain('border-dashed');
    expect(within(row).getByText('Market we watch: Denmark')).toBeVisible();
    expect(within(row).queryByText(/Outside our scope/)).toBeNull();
    expect([...row.querySelectorAll('[data-pill]')].map((pill) => pill.getAttribute('data-pill'))).toEqual(['brand', 'information', 'negative']);
  });

  it('renders the pills of the row slot order and links to the obligation', async () => {
    serve({ items: [], total: 0 });
    renderIn(<ObligationRow obligation={research} />);
    const row = await screen.findByRole('link');
    expect(row).toHaveAttribute('href', '/inventory/obligations/ob-1');
    expect(row).toHaveAttribute('data-obligation', 'obl-research-payments');
    expect(row).not.toHaveAttribute('data-outside-footprint');
    expect(row.className).toContain('border-line');
    expect(row.className).not.toContain('border-dashed');
    expect([...row.querySelectorAll('[data-pill]')].map((pill) => [pill.getAttribute('data-pill'), pill.textContent])).toEqual([
      ['brand', 'FFFS 2017:2'],
      ['notice', '1 open change'],
      ['brand', 'Research'],
      ['information', 'Custody'],
    ]);
  });

  it('renders a row outside the footprint dashed, with its reason, and falls back to the ref label with no title', async () => {
    serve({ items: [], total: 0 });
    renderIn(<ObligationRow obligation={{ ...adviceOnly, title: null }} />);
    const row = await screen.findByRole('link');
    expect(row).toHaveAttribute('data-outside-footprint', '');
    expect(row.className).toContain('border-dashed');
    expect(within(row).getByRole('heading', { level: 3 })).toHaveTextContent('9 kap.');
    expect(within(row).getByText('Outside our scope: Advice')).toBeVisible();
    // Not binding and a gap, each pill from its slot or kind; no change waits for approval (D-75).
    expect([...row.querySelectorAll('[data-pill]')].map((pill) => pill.getAttribute('data-pill'))).toEqual(['brand', 'information', 'negative']);
  });
});

describe('InventoryScreen', () => {
  beforeEach(() => {
    resetApiForTests();
    nav.search = 'group=none';
    nav.replace.mockReset();
    window.history.replaceState(null, '');
  });

  it('shows the loading state, then the rows and the total', async () => {
    serve({ items: [research, adviceOnly], total: 2 });
    renderIn(<InventoryScreen />);
    expect(screen.getByRole('status')).toHaveAttribute('data-loading-state');
    await waitFor(() => expect(screen.getByText('2 obligations')).toBeVisible());
    // Scoped to the obligation rows: the screen's own "Library updates" link
    // (chunk4-T19) sits in the head, beside the rows, not among them.
    expect(within(document.querySelector('[data-obligation-rows]') as HTMLElement).getAllByRole('link')).toHaveLength(2);
    expect(screen.queryByText(/Showing the first/)).toBeNull();
  });

  it('pages through the library, a chosen number of rows a page or every row at once', async () => {
    const sent = serve({ items: [research], total: 242 });
    renderIn(<InventoryScreen />);
    const pager = (await screen.findByText('1–1 of 242')).closest('[data-list-pager]') as HTMLElement;
    expect(within(pager).getByRole('button', { name: 'Previous' })).toBeDisabled();
    fireEvent.click(within(pager).getByRole('button', { name: 'Next' }));
    await waitFor(() => expect(sent.filter((s) => s.path === '/api/v1/obligations').at(-1)?.params).toMatchObject({ limit: 20, offset: 20 }));

    // "All" reads every page at the route's maximum, the pages after the first side by side.
    fireEvent.change(within(pager).getByRole('combobox'), { target: { value: 'all' } });
    await waitFor(() => {
      const pages = sent.filter((s) => s.path === '/api/v1/obligations').map((s) => s.params as { limit?: number; offset?: number } | undefined);
      const offsets = pages.filter((params) => params?.limit === 100).map((params) => params?.offset);
      expect(offsets).toEqual([0, 100, 200]);
    });
    expect(within(document.querySelector('[data-list-pager]') as HTMLElement).queryByRole('button', { name: 'Next' })).toBeNull();
  });

  it('offers a retry when the read fails', async () => {
    const sent = serve('error');
    renderIn(<InventoryScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Try again' }));
    await waitFor(() => expect(sent.filter((s) => s.path === '/api/v1/obligations').length).toBeGreaterThan(1));
    expect(screen.getByText('Could not load the inventory')).toBeVisible();
  });

  it('offers every item when a filter matched nothing', async () => {
    nav.search = 'group=none&service=advice';
    serve({ items: [], total: 0 });
    renderIn(<InventoryScreen />);
    expect(await screen.findByText('No obligations match')).toBeVisible();
    expect(screen.getByRole('link', { name: 'Show all items' })).toHaveAttribute('href', '/inventory?group=none&service=advice&scope=all');
  });

  it('drops the offer once the reader is already looking outside the footprint', async () => {
    nav.search = 'group=none&service=advice&scope=all';
    serve({ items: [], total: 0 });
    renderIn(<InventoryScreen />);
    expect(await screen.findByText('No obligations match')).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Show all items' })).toBeNull();
  });

  it.each([['footprint.request'], ['footprint.approve']])('points a holder of %s at the regulatory scope when nothing is in it yet', async (permission) => {
    serve({ items: [], total: 0 });
    renderIn(<InventoryScreen />, ['library.read', permission]);
    expect(await screen.findByText('The library has nothing in our scope yet')).toBeVisible();
    expect(screen.getByRole('link', { name: 'Check the regulatory scope under Admin' })).toHaveAttribute('href', '/admin/footprint');
  });

  it('shows the empty state without the link to a reader who cannot open the regulatory scope', async () => {
    serve({ items: [], total: 0 });
    renderIn(<InventoryScreen />, ['library.read']);
    expect(await screen.findByText('The library has nothing in our scope yet')).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Check the regulatory scope under Admin' })).toBeNull();
  });

  it('reads as of a date, banners it and goes back to today', async () => {
    nav.search = 'group=none&asOf=2026-06-01';
    const sent = serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    expect(await screen.findByText('Showing the versions in force on 1 Jun 2026.')).toBeVisible();
    expect(sent.find((s) => s.path === '/api/v1/obligations')?.params).toMatchObject({ asOf: '2026-06-01' });
    fireEvent.click(screen.getByRole('button', { name: 'Back to today' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none');
  });

  it('stores a filter chosen in the sheet as a key in the URL, never a label', async () => {
    serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    const sheet = await openFilters();
    fireEvent.click(await within(within(sheet).getByRole('group', { name: 'Regime' })).findByRole('button', { name: 'Securities' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&regime=securities');

    fireEvent.click(await within(within(sheet).getByRole('group', { name: 'Duty type' })).findByRole('button', { name: 'Conduct' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&dutyType=conduct');
    fireEvent.change(within(sheet).getByLabelText('As of'), { target: { value: '2026-09-16' } });
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&asOf=2026-09-16');
    // Done only closes: every change above applied at once.
    fireEvent.click(within(sheet).getByRole('button', { name: 'Done' }));
    expect(screen.queryByRole('dialog', { name: 'Filters' })).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Show all items' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&scope=all');
  });

  it('clears a pressed value when it is pressed again, and everything with "Clear all"', async () => {
    nav.search = 'group=none&regime=securities&asOf=2026-06-01';
    serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    const sheet = await openFilters();
    const securities = await within(within(sheet).getByRole('group', { name: 'Regime' })).findByRole('button', { name: 'Securities' });
    expect(securities).toHaveAttribute('aria-pressed', 'true');
    fireEvent.click(securities);
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&asOf=2026-06-01');
    fireEvent.click(within(sheet).getByRole('button', { name: 'Clear all' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none');
  });

  it('offers only the regimes inside the scope, and every one under "Show all items"', async () => {
    serve({ items: [research], total: 1 });
    const { unmount } = renderIn(<InventoryScreen />);
    let regime = within(await openFilters()).getByRole('group', { name: 'Regime' });
    await waitFor(() => expect(within(regime).getAllByRole('button').map((chip) => chip.textContent)).toEqual(['Securities']));
    // Services restrict nothing in this scope, so every one is offered.
    await waitFor(() => expect(within(screen.getByRole('group', { name: 'Service' })).getAllByRole('button').map((chip) => chip.textContent)).toEqual(['Advice', 'Custody']));
    unmount();

    nav.search = 'group=none&scope=all';
    renderIn(<InventoryScreen />);
    regime = within(await openFilters()).getByRole('group', { name: 'Regime' });
    await waitFor(() => expect(within(regime).getAllByRole('button').map((chip) => chip.textContent)).toEqual(['Securities', 'Insurance']));
  });

  it('offers the countries first in the sheet, only those inside the scope, and any number of them', async () => {
    serve({ items: [research], total: 1 });
    const { unmount } = renderIn(<InventoryScreen />);
    const sheet = await openFilters();
    const country = within(sheet).getByRole('group', { name: 'Country' });
    expect(sheet.querySelector('fieldset')).toBe(country);
    // Norway is only watched and Finland not followed; the Union and the standards bodies stay.
    await waitFor(() => expect(within(country).getAllByRole('button').map((chip) => chip.textContent)).toEqual(['European Union', 'Sweden', 'Denmark', 'International']));
    fireEvent.click(within(country).getByRole('button', { name: 'Sweden' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none&jurisdiction=se');
    unmount();

    nav.search = 'group=none&jurisdiction=se';
    const second = renderIn(<InventoryScreen />);
    let chips = within(await openFilters()).getByRole('group', { name: 'Country' });
    await waitFor(() => expect(within(chips).getByRole('button', { name: 'Sweden' })).toHaveAttribute('aria-pressed', 'true'));
    fireEvent.click(within(chips).getByRole('button', { name: 'Denmark' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none&jurisdiction=se&jurisdiction=dk');
    fireEvent.click(within(chips).getByRole('button', { name: 'Sweden' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none');
    second.unmount();

    nav.search = 'group=none&scope=watched';
    const watched = renderIn(<InventoryScreen />);
    chips = within(await openFilters()).getByRole('group', { name: 'Country' });
    await waitFor(() => expect(within(chips).getAllByRole('button').map((chip) => chip.textContent)).toEqual(['Norway']));
    watched.unmount();

    nav.search = 'group=none&scope=all';
    renderIn(<InventoryScreen />);
    chips = within(await openFilters()).getByRole('group', { name: 'Country' });
    await waitFor(() => expect(within(chips).getAllByRole('button')).toHaveLength(jurisdictions.length));
  });

  it('asks the list for the chosen countries and shows one removable chip for each', async () => {
    nav.search = 'group=none&jurisdiction=se&jurisdiction=no';
    const sent = serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    await waitFor(() => expect([...document.querySelectorAll('[data-set-filter]')].map((chip) => chip.textContent)).toEqual(['Sweden', 'Norway']));
    expect((sent.find((s) => s.path === '/api/v1/obligations')?.params as { jurisdiction?: string[] }).jurisdiction).toEqual(['se', 'no']);
    fireEvent.click(screen.getByRole('button', { name: 'Remove the Country filter, Norway' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&jurisdiction=se');
  });

  it('shows each set filter as a chip that removes it, then "Clear filters" for all of them', async () => {
    nav.search = 'group=none&regime=securities&dutyType=conduct';
    serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    await waitFor(() => expect([...document.querySelectorAll('[data-set-filter]')].map((chip) => chip.textContent)).toEqual(['Securities', 'Conduct']));
    fireEvent.click(screen.getByRole('button', { name: 'Remove the Regime filter, Securities' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&dutyType=conduct');
    fireEvent.click(screen.getByRole('button', { name: 'Clear filters' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none');
  });

  it('offers the scope as one filter of three values, exactly one pressed', async () => {
    serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    const scope = await screen.findByRole('group', { name: 'Scope' });
    expect(within(scope).getAllByRole('button').map((chip) => [chip.textContent, chip.getAttribute('aria-pressed')])).toEqual([
      ['My scope', 'true'],
      ['Markets we watch', 'false'],
      ['Show all items', 'false'],
    ]);
    fireEvent.click(within(scope).getByRole('button', { name: 'Markets we watch' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&scope=watched');
  });

  it('asks for what the watched markets add and names each row\'s market under "Markets we watch"', async () => {
    nav.search = 'group=none&scope=watched';
    const danish: Obligation = { ...research, id: 'ob-dk', inFootprint: false, jurisdiction: { key: 'dk', kind: 'country', label: 'Denmark' } };
    const sent = serve({ items: [danish], total: 1 });
    renderIn(<InventoryScreen />);
    expect(await screen.findByText('Market we watch: Denmark')).toBeVisible();
    expect(sent.find((s) => s.path === '/api/v1/obligations')?.params).toMatchObject({ footprint: 'watched' });
    expect(screen.getByRole('button', { name: 'Markets we watch' })).toHaveAttribute('aria-pressed', 'true');
    expect(document.querySelector('[data-obligation-rows] [data-outside-footprint]')).toBeNull();
  });

  it('says the watched markets add nothing, with no offer to look outside, when that view is empty', async () => {
    nav.search = 'group=none&service=advice&scope=watched';
    serve({ items: [], total: 0 });
    renderIn(<InventoryScreen />);
    expect(await screen.findByText('The markets we watch add nothing here')).toBeVisible();
    expect(screen.queryByText('No obligations match')).toBeNull();
    expect(screen.queryByRole('link', { name: 'Show all items' })).toBeNull();
  });

  it('asks for everything with the reason once "Show all items" is on', async () => {
    nav.search = 'group=none&scope=all';
    const sent = serve({ items: [adviceOnly], total: 1 });
    renderIn(<InventoryScreen />);
    await waitFor(() => expect(document.querySelector('[data-obligation-rows] [data-outside-footprint]')).not.toBeNull());
    expect(sent.find((s) => s.path === '/api/v1/obligations')?.params).toMatchObject({ footprint: 'all' });
    expect(screen.getByRole('button', { name: 'Show all items' })).toHaveAttribute('aria-pressed', 'true');
  });

  it('reads the instrument options, each with its obligation count, at the route maximum of 100, only once the sheet opens', async () => {
    const sent = serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    await screen.findByText('1 obligation');
    // Nothing is set and the sheet is shut, so a hundred instruments are not read.
    expect(sent.filter((s) => s.path === '/api/v1/instruments')).toEqual([]);
    const picker = within(within(await openFilters()).getByRole('group', { name: 'Regulation' }));
    const option = await picker.findByRole('button', { name: 'FFFS 2017:2 (2)' });
    expect(picker.getByRole('button', { name: 'All regulations' })).toHaveAttribute('aria-pressed', 'true');
    expect(sent.filter((s) => s.path === '/api/v1/instruments').map((s) => s.params)).toEqual([expect.objectContaining({ limit: 100 })]);
    fireEvent.click(option);
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&instrument=fffs-2017-2');
  });

  it('reads the terms, the scope and the duty types only once the sheet opens, so the rows never wait behind them', async () => {
    const sent = serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    await screen.findByText('1 obligation');
    const sheetReads = () => sent.filter((s) => ['/api/v1/taxonomy/terms', '/api/v1/tenant/footprint', '/api/v1/vocab/duty_type'].includes(s.path));
    expect(sheetReads()).toEqual([]);
    await openFilters();
    await waitFor(() => expect(sheetReads().map((s) => s.path).sort()).toEqual(['/api/v1/taxonomy/terms', '/api/v1/taxonomy/terms', '/api/v1/tenant/footprint', '/api/v1/vocab/duty_type']));
  });

  it('finds an instrument by its name inside the sheet', async () => {
    const lvm: Instrument = { ...fffs, id: 'in-3', stableKey: 'sfs-2007-528', shortName: 'LVM' };
    serve({ items: [research], total: 1 }, { items: [fffs, lvm], total: 2 });
    renderIn(<InventoryScreen />);
    const picker = within(within(await openFilters()).getByRole('group', { name: 'Regulation' }));
    await picker.findByRole('button', { name: 'LVM (2)' });
    fireEvent.change(picker.getByRole('searchbox', { name: 'Find a regulation' }), { target: { value: 'lv' } });
    expect(picker.queryByRole('button', { name: 'FFFS 2017:2 (2)' })).toBeNull();
    expect(picker.getByRole('button', { name: 'LVM (2)' })).toBeVisible();
  });

  it('finds a regulation shown by its reference by the name it is called', async () => {
    const godSkik: Instrument = {
      ...fffs,
      id: 'in-4',
      stableKey: 'bek-2016-330',
      shortName: 'BEK 330/2016',
      name: { text: 'Bekendtgørelse om god skik for finansielle virksomheder', language: 'da', isOriginal: true, isMachine: false },
    };
    serve({ items: [research], total: 1 }, { items: [fffs, godSkik], total: 2 });
    renderIn(<InventoryScreen />);
    const picker = within(within(await openFilters()).getByRole('group', { name: 'Regulation' }));
    await picker.findByRole('button', { name: 'BEK 330/2016 (2)' });
    fireEvent.change(picker.getByRole('searchbox', { name: 'Find a regulation' }), { target: { value: 'god skik' } });
    expect(picker.queryByRole('button', { name: 'FFFS 2017:2 (2)' })).toBeNull();
    expect(picker.getByRole('button', { name: 'BEK 330/2016 (2)' })).toBeVisible();
  });

  it('names an instrument outside our scope in its chip while it filters, read from the instruments outside it', async () => {
    // An instrument outside our scope, reached from its own card: the list is
    // filtered by it, so the chip names it from the instruments outside our
    // scope, read only for this.
    nav.search = 'group=none&instrument=lfd-2005-405';
    const lfd: Instrument = { ...fffs, id: 'in-2', stableKey: 'lfd-2005-405', shortName: 'LFD', inFootprint: false };
    const sent = serve({ items: [], total: 0 }, { items: [fffs], total: 1 }, { items: [fffs, lfd], total: 2 });
    renderIn(<InventoryScreen />);
    expect(await screen.findByRole('button', { name: 'Remove the Regulation filter, LFD' })).toBeVisible();
    expect(sent.filter((s) => s.path === '/api/v1/instruments').map((s) => s.params)).toContainEqual(expect.objectContaining({ footprint: 'all', limit: 100 }));
    expect(sent.find((s) => s.path === '/api/v1/obligations')?.params).toMatchObject({ instrument: 'lfd-2005-405' });
    fireEvent.click(screen.getByRole('button', { name: 'Remove the Regulation filter, LFD' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none');
  });

  it('falls back to the key only for an instrument no read names', async () => {
    nav.search = 'group=none&instrument=sfs-1999-999';
    const sent = serve({ items: [], total: 0 });
    renderIn(<InventoryScreen />);
    // Neither the options in our scope nor the ones outside it name this key.
    await waitFor(() => expect(sent.filter((s) => s.path === '/api/v1/instruments').map((s) => s.params)).toContainEqual(expect.objectContaining({ footprint: 'all' })));
    expect(await screen.findByRole('button', { name: 'Remove the Regulation filter, sfs-1999-999' })).toBeVisible();
  });

  it('asks for the instruments outside our scope only when the picked one is not an option', async () => {
    nav.search = 'group=none&instrument=fffs-2017-2';
    const sent = serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    expect(await screen.findByRole('button', { name: 'Remove the Regulation filter, FFFS 2017:2' })).toBeVisible();
    await screen.findByText('1 obligation');
    expect(sent.filter((s) => s.path === '/api/v1/instruments').map((s) => s.params)).not.toContainEqual(expect.objectContaining({ footprint: 'all' }));
  });

  it('searches inside the scope and every filter that is set, over obligations and provisions, and Clear returns the list', async () => {
    nav.search = 'group=none&instrument=fffs-2017-2&regime=securities&dutyType=conduct&asOf=2026-06-01&scope=watched';
    const sent = serve({ items: [research], total: 1 }, undefined, undefined, [obligationHit, provisionHit]);
    renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    fireEvent.change(await screen.findByRole('searchbox', { name: 'Search the inventory' }), { target: { value: ' appropriateness ' } });
    fireEvent.submit(screen.getByRole('search'));
    expect(await screen.findByText('2 results')).toBeVisible();
    expect(sent.find((s) => s.path === '/api/v1/search')?.body).toEqual({
      q: 'appropriateness',
      limit: 20,
      types: ['obligation', 'provision'],
      asOf: '2026-06-01',
      filters: { footprint: 'watched', instrument: 'fffs-2017-2', term: ['regime:securities'], dutyType: 'conduct' },
    });
    const rows = document.querySelector('[data-search-rows]') as HTMLElement;
    expect(within(rows).getByRole('link')).toHaveAttribute('href', '/inventory/obligations/ob-1');
    expect(rows.querySelector('[data-hit-type="provision"]')).toHaveTextContent('9 kap. Protection of clients');
    expect(within(rows).getAllByText('appropriateness')[0]?.tagName).toBe('MARK');
    // The words typed are the bank's own: they never reach the address bar.
    expect(nav.replace).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: 'Clear the search' }));
    expect(await screen.findByRole('link', { name: /Pay for third-party research/ })).toBeVisible();
    expect(document.querySelector('[data-search-rows]')).toBeNull();
  });

  it('says a search matched nothing and offers every item', async () => {
    serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    fireEvent.change(await screen.findByRole('searchbox', { name: 'Search the inventory' }), { target: { value: 'crypto custody' } });
    fireEvent.submit(screen.getByRole('search'));
    expect(await screen.findByText('No match in the inventory')).toBeVisible();
    expect(screen.getByRole('link', { name: 'Show all items' })).toHaveAttribute('href', '/inventory?group=none&scope=all');
  });

  it('shows the obligations search only to a reader who may search, and the regulation finder to every reader', async () => {
    serve({ items: [research], total: 1 });
    const { unmount } = renderIn(<InventoryScreen />, ['library.read']);
    await screen.findByText('1 obligation');
    expect(screen.queryByRole('searchbox', { name: 'Search the inventory' })).toBeNull();
    unmount();

    nav.search = '';
    renderIn(<InventoryScreen />, ['library.read']);
    expect(await screen.findByRole('searchbox', { name: 'Search the inventory' })).toBeVisible();
  });

  it('switches the grouping in the URL, carrying the filters, and starts the search again', async () => {
    nav.search = 'group=none&regime=securities&scope=all';
    serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    await screen.findByText('1 obligation');
    const group = screen.getByRole('group', { name: 'Group by' });
    expect(within(group).getByRole('button', { name: 'None' })).toHaveAttribute('aria-pressed', 'true');
    fireEvent.change(screen.getByRole('searchbox', { name: 'Search the inventory' }), { target: { value: 'research' } });
    fireEvent.click(within(group).getByRole('button', { name: 'Regulation' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?regime=securities&scope=all');
    expect(screen.getByRole('searchbox', { name: 'Search the inventory' })).toHaveValue('');
  });
});

// Group by Regulation, the default (INV-S24): a page of regulations, each with its counts,
// opening in place to its obligations.
describe('the inventory grouped by regulation', () => {
  beforeEach(() => {
    resetApiForTests();
    nav.search = '';
    nav.replace.mockReset();
    // The kept search lives in the tab's history entry, which outlives a test.
    window.history.replaceState(null, '');
  });

  const lvm: Instrument = { ...fffs, id: 'in-2', stableKey: 'sfs-2007-528', shortName: 'LVM', name: null, obligationCount: 0, counts: { inLibrary: 0, inScope: 0, undecided: 0, openGaps: 0 } };

  it('lists regulations with their counts, and one alone on the page starts open with its obligations', async () => {
    const sent = serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />);
    await waitFor(() => expect(screen.getByText('1 regulation')).toBeVisible());
    expect(screen.getByRole('group', { name: 'Group by' })).toBeVisible();
    const row = document.querySelector('[data-instrument="fffs-2017-2"]') as HTMLElement;
    expect(within(row).getByRole('link', { name: 'FFFS 2017:2 om värdepappersrörelse' })).toHaveAttribute('href', '/inventory/instruments/in-1');
    expect([...row.querySelectorAll('[data-regulation-counts] li')].map((item) => item.textContent)).toEqual(['3 in the library', '2 in your scope', '1 to decide', '1 open gap']);
    expect(within(row).getByRole('button', { name: 'Hide the obligations' })).toHaveAttribute('aria-expanded', 'true');
    expect(await within(row).findByText('Pay for third-party research only under the permitted models')).toBeVisible();
    // One read for the page of regulations, the lede's total included; the opened one reads its own obligations.
    expect(sent.filter((s) => s.path === '/api/v1/instruments')).toHaveLength(1);
    expect(sent.filter((s) => s.path === '/api/v1/obligations').map((s) => s.params)).toEqual([expect.objectContaining({ instrument: 'fffs-2017-2', limit: 20, offset: 0 })]);
    expect(screen.queryByRole('link', { name: /on the regulation's page/ })).toBeNull();
  });

  it('starts closed with more than one regulation, opens a regulation in place, and says so of one with nothing in view', async () => {
    const sent = serve({ items: [research], total: 40 }, { items: [fffs, lvm], total: 2 });
    renderIn(<InventoryScreen />);
    await screen.findByText('2 regulations');
    expect(sent.some((s) => s.path === '/api/v1/obligations')).toBe(false);
    const empty = document.querySelector('[data-instrument="sfs-2007-528"]') as HTMLElement;
    expect(within(empty).getByText('The library holds no obligation under it yet.')).toBeVisible();
    expect(within(empty).queryByRole('button')).toBeNull();

    const row = document.querySelector('[data-instrument="fffs-2017-2"]') as HTMLElement;
    const toggle = within(row).getByRole('button', { name: 'Show 2 obligations' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(toggle);
    expect(await within(row).findByText('Pay for third-party research only under the permitted models')).toBeVisible();
    // More than a page: the first ones here, the rest on the regulation's own page.
    expect(within(row).getByRole('link', { name: "All 40 on the regulation's page" })).toHaveAttribute('href', '/inventory/instruments/in-1');
    fireEvent.click(within(row).getByRole('button', { name: 'Hide the obligations' }));
    expect(within(row).queryByText('Pay for third-party research only under the permitted models')).toBeNull();
  });

  it('says a directive binds through national law, and a regulation with obligations outside the view says that', async () => {
    const directive: Instrument = { ...lvm, id: 'in-4', stableKey: 'mifid-ii', level: { key: 'eu_directive', kind: null, label: 'EU directive' } };
    const outside: Instrument = { ...lvm, id: 'in-5', stableKey: 'lfd', counts: { inLibrary: 2, inScope: 0, undecided: null, openGaps: null } };
    serve({ items: [], total: 0 }, { items: [directive, outside], total: 2 });
    renderIn(<InventoryScreen />);
    await screen.findByText('2 regulations');
    expect(within(document.querySelector('[data-instrument="mifid-ii"]') as HTMLElement).getByText(/A directive binds the member states/)).toBeVisible();
    const row = document.querySelector('[data-instrument="lfd"]') as HTMLElement;
    expect(within(row).getByText('None of its obligations is in this view.')).toBeVisible();
    // The register's counts go only to a reader of the register, so a row without them names the library's alone.
    expect([...row.querySelectorAll('[data-regulation-counts] li')].map((item) => item.textContent)).toEqual(['2 in the library', '0 in your scope']);
  });

  it('asks for regulations with every filter, the obligation filters included, and their rows without the regime', async () => {
    nav.search = 'regime=securities&service=advice&dutyType=conduct&applicability=applies&asOf=2026-09-16&jurisdiction=se';
    const sent = serve({ items: [research], total: 1 });
    renderIn(<InventoryScreen />, ['library.read', 'register.read']);
    await screen.findByText('1 regulation');
    expect(sent.find((s) => s.path === '/api/v1/instruments')?.params).toEqual(
      expect.objectContaining({ regime: 'securities', term: ['service_type:advice'], dutyType: 'conduct', applicability: 'applies', jurisdiction: ['se'] }),
    );
    expect(sent.find((s) => s.path === '/api/v1/instruments')?.params).not.toHaveProperty('asOf');
    await waitFor(() => expect(sent.find((s) => s.path === '/api/v1/obligations')?.params).toBeDefined());
    const rows = sent.find((s) => s.path === '/api/v1/obligations')?.params as Record<string, unknown>;
    expect(rows).toMatchObject({ instrument: 'fffs-2017-2', term: ['service_type:advice'], dutyType: 'conduct', applicability: 'applies', asOf: '2026-09-16', jurisdiction: ['se'] });
    expect(rows.term).not.toContain('regime:securities');
    expect(screen.getByText(/Showing the versions in force on/)).toBeVisible();

    // The sheet offers the obligations' filters here too.
    const sheet = await openFilters();
    expect(within(sheet).getByRole('group', { name: 'Duty type' })).toBeVisible();
    fireEvent.click(await within(within(sheet).getByRole('group', { name: 'Duty type' })).findByRole('button', { name: 'Conduct' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?regime=securities&service=advice&asOf=2026-09-16&jurisdiction=se&applicability=applies');
  });

  it('finds regulations by reference or name, and only that, for a reader without search.use', async () => {
    const sent = serve({ items: [], total: 0 }, { items: [], total: 0 });
    renderIn(<InventoryScreen />);
    const box = await screen.findByRole('searchbox', { name: 'Search the inventory' });
    expect(box).toHaveAttribute('placeholder', 'Find a regulation by reference or name');
    fireEvent.change(box, { target: { value: 'FFFS' } });
    fireEvent.submit(screen.getByRole('search'));
    expect(await screen.findByText('No match in the inventory')).toBeVisible();
    expect(screen.getByRole('link', { name: 'Show all items' })).toHaveAttribute('href', '/inventory?scope=all');
    // Exactly two reads of the regulations, the list and the name search, and never the obligation search.
    expect(sent.filter((s) => s.path.startsWith('/api/v1/instruments')).map((s) => [s.method, s.path, s.params, s.body])).toEqual([
      ['get', '/api/v1/instruments', { limit: 20, offset: 0 }, null],
      ['get', '/api/v1/instruments', { q: 'FFFS', limit: 20, offset: 0 }, null],
    ]);
  });

  it('says how many regulations a name search found, by name', async () => {
    serve({ items: [], total: 0 }, { items: [fffs, lvm], total: 2 });
    renderIn(<InventoryScreen />);
    fireEvent.change(await screen.findByRole('searchbox', { name: 'Search the inventory' }), { target: { value: 'FFFS' } });
    fireEvent.submit(screen.getByRole('search'));
    expect(await screen.findByText('2 regulations match by reference or name')).toHaveAttribute('role', 'status');
  });

  /** A regulation's row once it is on screen. */
  const findRow = (key: string) =>
    waitFor(() => {
      const row = document.querySelector(`[data-instrument="${key}"]`);
      expect(row).not.toBeNull();
      return row as HTMLElement;
    });

  /** Runs a search in the box. */
  async function search(phrase: string) {
    fireEvent.change(await screen.findByRole('searchbox', { name: 'Search the inventory' }), { target: { value: phrase } });
    fireEvent.submit(screen.getByRole('search'));
  }

  it('finds regulations by their obligations for a holder of search.use, in a body, opens each to its matches and says how many of its obligations match', async () => {
    const found: Instrument = { ...fffs, matches: [research], foundByName: false };
    const sent = serve({ items: [], total: 0 }, { items: [found, lvm], total: 2, matchesComplete: true } as { items: Instrument[]; total: number });
    const view = renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    expect(await screen.findByRole('searchbox', { name: 'Search the inventory' })).toHaveAttribute('placeholder', 'Search regulations and their obligations, like PRIN 2A or nudging in onboarding');
    await search(' research ');
    await screen.findByText('2 regulations match by name or in their obligations');
    const row = await findRow('fffs-2017-2');
    expect(await within(row).findByText('1 of its 2 obligations matches, best first')).toHaveAttribute('data-regulation-matches', 'every');
    // The phrase travels in the body, never in an address.
    expect(sent.filter((s) => s.path === '/api/v1/instruments/search').map((s) => [s.method, s.params, s.body])).toEqual([['post', null, { q: 'research', footprint: 'in', limit: 20, offset: 0 }]]);
    expect(sent.filter((s) => s.path === '/api/v1/instruments').map((s) => s.params)).toEqual([{ limit: 20, offset: 0 }]);
    expect(screen.getByText('2 regulations match by name or in their obligations')).toHaveAttribute('role', 'status');
    expect(document.querySelector('[data-search-partial]')).toBeNull();
    expect(within(row).getByRole('group', { name: '1 of its 2 obligations matches, best first' })).toHaveTextContent('Pay for third-party research only under the permitted models');
    const link = within(row).getByRole('link', { name: 'Search “research” on the regulation’s page' });
    expect(link).toHaveAttribute('href', '/inventory/instruments/in-1#q=research');
    expect(link).toHaveAccessibleDescription('FFFS 2017:2');
    // The matches came with the page: no regulation reads its obligations of its own.
    expect(sent.some((s) => s.path === '/api/v1/obligations')).toBe(false);
    // Open, the toggle hides the matches; closed, it names them; reopened, the same rows.
    const toggle = within(row).getByRole('button', { name: 'Hide the matches' });
    expect(toggle).toHaveAccessibleDescription('FFFS 2017:2');
    fireEvent.click(toggle);
    fireEvent.click(within(row).getByRole('button', { name: 'Show 1 match' }));
    expect(within(row).getByText('1 of its 2 obligations matches, best first')).toBeVisible();
    // The search stays in this tab's history entry, never the address, so coming back finds it again.
    expect((window.history.state as Record<string, unknown>).cwInventorySearch).toBe('research');
    view.unmount();
    renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    expect(await screen.findByRole('searchbox', { name: 'Search the inventory' })).toHaveValue('research');
    expect(await screen.findByText('1 of its 2 obligations matches, best first')).toBeVisible();
  });

  it('says "at least" when the search may have left a match out, with the line that says how to find the rest, and the link keeps what the page keeps', async () => {
    nav.search = 'scope=all&asOf=2026-09-16&applicability=applies';
    const found: Instrument = { ...fffs, obligationCount: 1340, matches: [research, adviceOnly] };
    serve({ items: [], total: 0 }, { items: [found], total: 1, matchesComplete: false } as { items: Instrument[]; total: number });
    renderIn(<InventoryScreen />, ['library.read', 'search.use', 'register.read']);
    await search('research');
    expect(await screen.findByText('At least 2 of its 1,340 obligations match, best first')).toHaveAttribute('data-regulation-matches', 'at-least');
    expect(screen.getByText('The search shows its best matches. A more specific phrase or a filter finds the rest.')).toBeVisible();
    // Outside the bank's scope the page cannot keep the answer, so the link does not promise the same count.
    expect(screen.getByRole('link', { name: 'Search “research” on the regulation’s page, without the other filters' })).toHaveAttribute(
      'href',
      '/inventory/instruments/in-1#q=research&scope=all&asOf=2026-09-16',
    );
  });

  it('keeps a regulation found by its name closed during a search, says so, and leaves its matches one click away', async () => {
    const named: Instrument = { ...fffs, matches: [research], foundByName: true };
    const through: Instrument = { ...lvm, id: 'in-3', stableKey: 'lvm', obligationCount: 1, matches: [adviceOnly], foundByName: false };
    serve({ items: [], total: 0 }, { items: [named], total: 1, matchesComplete: true } as { items: Instrument[]; total: number });
    const view = renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    await search('FFFS');
    await screen.findByText('1 regulation matches by name or in its obligations');
    const row = await findRow('fffs-2017-2');
    // Alone on the page and still closed: it was its name that matched.
    expect(await within(row).findByText('Found by its name')).toBeVisible();
    expect(within(row).getByRole('button', { name: 'Show 1 match' })).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(within(row).getByRole('button', { name: 'Show 1 match' }));
    expect(within(row).getByText('Pay for third-party research only under the permitted models')).toBeVisible();
    view.unmount();

    serve({ items: [], total: 0 }, { items: [named, through], total: 2, matchesComplete: true } as { items: Instrument[]; total: number });
    window.history.replaceState(null, '');
    renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    await search('advice');
    await screen.findByText('2 regulations match by name or in their obligations');
    const other = await findRow('lvm');
    expect(await within(other).findByRole('button', { name: 'Hide the matches' })).toHaveAttribute('aria-expanded', 'true');
    expect(within(other).queryByText('Found by its name')).toBeNull();
  });

  it('opens the regulations a new search found afresh, whatever was toggled before', async () => {
    const found: Instrument = { ...fffs, matches: [research], foundByName: false };
    serve({ items: [], total: 0 }, { items: [found, lvm], total: 2, matchesComplete: true } as { items: Instrument[]; total: number });
    renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    await search('research');
    await screen.findByText('2 regulations match by name or in their obligations');
    const row = () => document.querySelector('[data-instrument="fffs-2017-2"]') as HTMLElement;
    fireEvent.click(await within(row()).findByRole('button', { name: 'Hide the matches' }));
    expect(within(row()).getByRole('button', { name: 'Show 1 match' })).toHaveAttribute('aria-expanded', 'false');
    await search('payments');
    expect(await within(await findRow('fffs-2017-2')).findByRole('button', { name: 'Hide the matches' })).toHaveAttribute('aria-expanded', 'true');
  });

  it('says the search refused, not that the inventory failed, when it is rate limited or the phrase is refused', async () => {
    serve({ items: [], total: 0 }, { items: [fffs], total: 1 }, undefined, [], { status: 429, data: { code: 'rate_limited', detail: 'Too many searches.' } });
    const limited = renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    await search('research');
    expect(await screen.findByText('Search is not answering')).toBeVisible();
    expect(screen.getByText('You have searched a lot in a short time. Wait a minute, then try again.')).toBeVisible();
    expect(screen.queryByText('Could not load the inventory')).toBeNull();
    limited.unmount();

    window.history.replaceState(null, '');
    serve({ items: [], total: 0 }, { items: [fffs], total: 1 }, undefined, [], { status: 422, data: { code: 'validation_error', detail: 'At most 20 terms.' } });
    const refused = renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    await search('research');
    expect(await screen.findByText('The search could not run with this phrase. Try a shorter phrase, or clear a filter.')).toBeVisible();
    refused.unmount();

    window.history.replaceState(null, '');
    serve({ items: [], total: 0 }, { items: [fffs], total: 1 }, undefined, [], { status: 500 });
    renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    await search('research');
    expect(await screen.findByText('Could not load the inventory')).toBeVisible();
  });

  it('reads at most one search per action: every row at once is not offered while searching', async () => {
    const found: Instrument = { ...fffs, matches: [research] };
    const sent = serve({ items: [], total: 0 }, { items: [found], total: 1, matchesComplete: true } as { items: Instrument[]; total: number });
    renderIn(<InventoryScreen />, ['library.read', 'search.use']);
    await screen.findByText('1 regulation');
    const perPage = () => screen.getByRole('combobox', { name: 'Per page' });
    fireEvent.change(perPage(), { target: { value: 'all' } });
    await search('research');
    await screen.findByText('1 of its 2 obligations matches, best first');
    expect([...perPage().querySelectorAll('option')].map((option) => option.getAttribute('value'))).toEqual(['20', '50', '100']);
    expect(sent.filter((s) => s.path === '/api/v1/instruments/search').map((s) => s.body)).toEqual([{ q: 'research', footprint: 'in', limit: 100, offset: 0 }]);
  });

  it('answers an empty page by the scope and the filters', async () => {
    nav.search = 'regime=securities';
    serve({ items: [], total: 0 }, { items: [], total: 0 });
    const narrowed = renderIn(<InventoryScreen />);
    expect(await screen.findByText('No regulations match')).toBeVisible();
    expect(screen.getByRole('link', { name: 'Show all items' })).toHaveAttribute('href', '/inventory?regime=securities&scope=all');
    narrowed.unmount();

    nav.search = 'scope=watched';
    const sent = serve({ items: [], total: 0 }, { items: [], total: 0 });
    const watched = renderIn(<InventoryScreen />);
    expect(await screen.findByText('The markets we watch add nothing here')).toBeVisible();
    expect(sent.find((s) => s.path === '/api/v1/instruments')?.params).toMatchObject({ footprint: 'watched' });
    watched.unmount();

    nav.search = '';
    serve({ items: [], total: 0 }, { items: [], total: 0 });
    renderIn(<InventoryScreen />);
    expect(await screen.findByText('The library has nothing in our scope yet')).toBeVisible();
  });

  it('asks for everything once "Show all items" is on, and dashes a regulation outside the scope', async () => {
    nav.search = 'scope=all';
    const sent = serve({ items: [], total: 0 }, { items: [], total: 0 }, { items: [{ ...fffs, inFootprint: false }, lvm], total: 2 });
    renderIn(<InventoryScreen />);
    await waitFor(() => expect(document.querySelector('[data-instrument-rows] [data-outside-footprint]')).not.toBeNull());
    expect(sent.find((s) => s.path === '/api/v1/instruments')?.params).toMatchObject({ footprint: 'all' });
    expect(screen.getByRole('button', { name: 'Show all items' })).toHaveAttribute('aria-pressed', 'true');
  });

  it('opens a link to the old Regulations tab grouped by regulation, its filters kept', async () => {
    nav.search = 'tab=instruments&regime=securities';
    serve({ items: [], total: 0 });
    renderIn(<InventoryScreen />);
    await waitFor(() => expect(nav.replace).toHaveBeenCalledWith('/inventory?regime=securities'));
    expect(screen.getByRole('button', { name: 'Regulation' })).toHaveAttribute('aria-pressed', 'true');
  });

  it('tags obligation rows of an opened regulation, and forgets them once it closes', async () => {
    serve({ items: [research, adviceOnly], total: 2 });
    renderIn(<InventoryScreen />, ['library.read', 'vocab.manage']);
    const row = (await screen.findByText('1 regulation')) && (document.querySelector('[data-instrument="fffs-2017-2"]') as HTMLElement);
    await within(row).findByText('Pay for third-party research only under the permitted models');
    fireEvent.click(document.querySelector('[data-obligation-select="obl-research-payments"]') as HTMLInputElement);
    expect(screen.getByRole('region', { name: 'Selection' })).toHaveTextContent('1 selected');
    expect(screen.getByRole('checkbox', { name: 'Select all 2 on this page' })).toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: 'Tag' }));
    expect(await screen.findByRole('dialog')).toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    fireEvent.click(within(row).getByRole('button', { name: 'Hide the obligations' }));
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Selection' })).toBeNull());
  });
});

describe('InstrumentRow', () => {
  beforeEach(() => {
    resetApiForTests();
    nav.search = '';
    nav.replace.mockReset();
  });

  const rows = { query: {}, watched: false, selectionFor: () => undefined, onRows: () => undefined, search: null };

  it('renders the header pills, the name as a link, the meta line and the counts', async () => {
    serve({ items: [], total: 0 });
    renderIn(<InstrumentRow instrument={fffs} open={false} onToggle={() => undefined} rows={rows} />);
    const row = await screen.findByRole('region', { name: 'FFFS 2017:2 om värdepappersrörelse' });
    expect(row).toHaveAttribute('data-instrument', 'fffs-2017-2');
    expect(row).not.toHaveAttribute('data-outside-footprint');
    expect(within(row).getByRole('link', { name: 'FFFS 2017:2 om värdepappersrörelse' })).toHaveAttribute('href', '/inventory/instruments/in-1');
    expect([...row.querySelectorAll('[data-pill]')].map((pill) => [pill.getAttribute('data-pill'), pill.textContent])).toEqual([
      ['brand', 'FFFS 2017:2'],
      ['information', 'Supervisory regulation'],
      ['information', 'Binding'],
      ['brand', 'Sweden'],
      ['information', 'Securities'],
    ]);
    expect(within(row).getByText('Finansinspektionen')).toBeVisible();
    expect(within(row).getByText('In force from 3 Jan 2018')).toBeVisible();
    expect(within(row).getByText('Implements MiFID II delegated directive (EU) 2017/593')).toBeVisible();
    // The count is the toggle's, not the meta line's.
    expect(within(row).queryByText('2 obligations')).toBeNull();
    expect(within(row).getByRole('button', { name: 'Show 2 obligations' })).toHaveAttribute('aria-expanded', 'false');
    expect(within(row).getByRole('list', { name: 'Its obligations' })).toHaveTextContent('3 in the library');
  });

  it('renders a row outside the footprint dashed, and falls back to the short name with no name', async () => {
    serve({ items: [], total: 0 });
    renderIn(<InstrumentRow instrument={{ ...fffs, name: null, inFootprint: false }} open={false} onToggle={() => undefined} rows={rows} />);
    const row = await screen.findByRole('region', { name: 'FFFS 2017:2' });
    expect(row).toHaveAttribute('data-outside-footprint', '');
    expect(row.className).toContain('border-dashed');
    expect(within(row).getByRole('heading', { level: 3 })).toHaveTextContent('FFFS 2017:2');
  });
});

// Bulk tagging (VOC-08; the card's blocks 1 to 12): a holder of vocab.manage selects
// rows on the page, picks one of the bank's tags, sees the server's preview and commits
// the ids that preview showed, in one call. Everyone reads the tags and the tag filter.
describe('bulk tagging on the inventory', () => {
  const third: Obligation = { ...research, id: 'ob-3', stableKey: 'obl-client-assets', refLabel: 'Client assets', title: { text: 'Keep client assets apart', language: 'en', isOriginal: true, isMachine: false }, tenantTags: [] };
  const tagRows = [
    { key: 'custody', kind: null, label: 'Custody', labels: { en: 'Custody' }, usageNote: '', sortOrder: 1, active: true, isSystem: false, isDefault: false, usageCount: 4, extra: {} },
    { key: 'onboarding', kind: null, label: 'Onboarding', labels: { en: 'Onboarding' }, usageNote: '', sortOrder: 2, active: true, isSystem: false, isDefault: false, usageCount: 2, extra: {} },
  ];
  const custody = { key: 'custody', kind: null, label: 'Custody' };

  /** The inventory's reads, the bank's tags, and whatever `write` answers for a POST. */
  function serveBulk(items: Obligation[], write: (sent: Sent) => Answer = () => ({ status: 500 }), tags: typeof tagRows = tagRows) {
    return installAdapter((sent) => {
      if (sent.method === 'post') return write(sent);
      if (sent.path === '/api/v1/obligations') return { status: 200, data: { items, total: items.length } };
      if (sent.path === '/api/v1/instruments') return { status: 200, data: { items: [fffs], total: 1 } };
      if (sent.path === '/api/v1/vocab/tenant_tag') return { status: 200, data: tags };
      if (sent.path === '/api/v1/taxonomy/terms') return { status: 200, data: { items: [], total: 0 } };
      if (sent.path === '/api/v1/tenant/footprint') return { status: 200, data: footprint };
      if (sent.path === '/api/v1/me') return { status: 200, data: { user: { id: 'u1', name: 'Sara', locale: 'en' }, tenant: { timezone: 'Europe/Stockholm' }, permissions: [], enrolmentPending: false } };
      return { status: 200, data: [] };
    });
  }

  /** Renders once and hands back a re-render over the same client, for a URL that changed. */
  function renderScreen(permissions: readonly string[]) {
    const { wrapper } = queryWrapper();
    const Wrapper = wrapper as (props: { children: ReactNode }) => ReactNode;
    const tree = () => (
      <Wrapper>
        <PermissionsProvider permissions={permissions}>
          <LocaleProvider locale="en">
            <InventoryScreen />
          </LocaleProvider>
        </PermissionsProvider>
      </Wrapper>
    );
    const view = render(tree());
    return () => view.rerender(tree());
  }

  function box(stableKey: string): HTMLInputElement {
    return document.querySelector(`[data-obligation-select="${stableKey}"]`) as HTMLInputElement;
  }

  async function chooseTag(text: string) {
    const dialog = await screen.findByRole('dialog');
    const input = within(dialog).getByRole('combobox');
    await waitFor(() => expect((input as HTMLInputElement).disabled).toBe(false));
    fireEvent.change(input, { target: { value: text } });
    fireEvent.keyDown(input, { key: 'Enter' });
    return dialog;
  }

  const outcome = (gained: string[], already: string[], skipped = 0) => ({
    status: 200,
    data: { tag: custody, subjectType: 'obligation', gained: { count: gained.length, ids: gained }, alreadyTagged: { count: already.length, ids: already }, skipped: { count: skipped } },
  });

  beforeEach(() => {
    resetApiForTests();
    nav.search = 'group=none';
    nav.replace.mockReset();
    window.history.replaceState(null, '');
  });

  afterEach(() => {
    vi.unstubAllEnvs();
  });

  it('shows a member without vocab.manage the tags and the filter, and no checkbox, select-all or Tag', async () => {
    serveBulk([research, adviceOnly]);
    renderScreen(['library.read']);
    await screen.findByText('2 obligations');
    expect(document.querySelectorAll('input[type="checkbox"]')).toHaveLength(0);
    expect(screen.queryByRole('button', { name: 'Tag' })).toBeNull();
    // The bank's tag on the row is an outlined information pill, from the row's facts.
    const pill = within(document.querySelector('[data-obligation="obl-research-payments"]') as HTMLElement).getByText('Custody').closest('[data-pill]');
    expect(pill).toHaveAttribute('data-pill', 'information');
    expect(pill).toHaveAttribute('data-outlined');
    const tags = within(await openFilters()).getByRole('group', { name: 'Our tags' });
    expect(await within(tags).findByRole('button', { name: 'Custody' })).toBeTruthy();
  });

  it('previews the selection, commits the ids the preview showed in one call, and shows the server\'s counts', async () => {
    const sent = serveBulk([research, adviceOnly, third], (s) =>
      // The preview skips ob-3; the commit answers what it did.
      isDryRun(s) ? outcome(['ob-2'], ['ob-1'], 1) : outcome(['ob-2'], ['ob-1']),
    );
    renderScreen(['library.read', 'vocab.manage']);
    await screen.findByText('3 obligations');
    fireEvent.click(box('obl-research-payments'));
    fireEvent.click(box('obl-suitability-statement'));
    fireEvent.click(box('obl-client-assets'));
    expect(screen.getByRole('region', { name: 'Selection' })).toHaveTextContent('3 selected');
    fireEvent.click(screen.getByRole('button', { name: 'Tag' }));
    const dialog = await chooseTag('Cust');
    expect(within(dialog).getByRole('heading', { name: 'Tag 3 obligations' })).toBeTruthy();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Preview' }));

    await within(dialog).findByRole('heading', { name: 'Add "Custody" to 3 obligations?' });
    const preview = sent.find((s) => s.path === '/api/v1/taggings/batch' && isDryRun(s));
    expect(preview?.body).toEqual({ tagKey: 'custody', subjectType: 'obligation', subjectIds: ['ob-1', 'ob-2', 'ob-3'] });
    expect(sent.filter((s) => s.path === '/api/v1/taggings/batch' && !isDryRun(s))).toHaveLength(0);
    expect(document.querySelector('[data-bulk-count="gained"]')).toHaveTextContent('1Would gain the tag');
    expect(document.querySelector('[data-bulk-count="already"]')).toHaveTextContent('1Already carry it');
    expect(document.querySelector('[data-bulk-count="skipped"]')).toHaveTextContent('1Skipped');
    expect(document.querySelector('[data-bulk-preview-row="gains"]')).toHaveTextContent('Give the retail client a suitability statement before an advised trade');
    expect(document.querySelector('[data-bulk-preview-row="carries"]')).toHaveTextContent('Pay for third-party research only under the permitted models');
    // A skipped record is counted and never named.
    expect(within(dialog).queryByText('Keep client assets apart')).toBeNull();
    expect(within(dialog).getByText('1 obligation is left out: you cannot read it any more, or it cannot be tagged.')).toBeTruthy();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Tag 1 obligation' }));
    await screen.findByText('"Custody" added to 1 obligation. 1 already carried it.');
    const batches = sent.filter((s) => s.path === '/api/v1/taggings/batch' && !isDryRun(s));
    expect(batches).toHaveLength(1);
    expect(batches[0]?.body).toEqual({ tagKey: 'custody', subjectType: 'obligation', subjectIds: ['ob-2', 'ob-1'] });
    expect(sent.filter((s) => s.path === '/api/v1/taggings')).toHaveLength(0);
    // The selection is cleared once the batch is in.
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(box('obl-research-payments').checked).toBe(false);
    expect(screen.queryByRole('region', { name: 'Selection' })).toBeNull();
  });

  it('keeps the selection through a filter change on the page, counts only rows still in view, and clears it when the page changes', async () => {
    serveBulk([research, adviceOnly]);
    const rerender = renderScreen(['library.read', 'vocab.manage']);
    await screen.findByText('2 obligations');
    fireEvent.click(box('obl-research-payments'));
    fireEvent.click(box('obl-suitability-statement'));
    expect(screen.getByRole('region', { name: 'Selection' })).toHaveTextContent('2 selected');

    // A filter that leaves one of the two in view: that one stays selected, and only it counts.
    serveBulk([research]);
    nav.search = 'group=none&regime=securities';
    rerender();
    await waitFor(() => expect(box('obl-research-payments')).not.toBeNull());
    expect(document.querySelector('[data-obligation="obl-suitability-statement"]')).toBeNull();
    expect(box('obl-research-payments').checked).toBe(true);
    expect(screen.getByRole('region', { name: 'Selection' })).toHaveTextContent('1 selected');

    // Another grouping and back. Nothing is selected any more.
    nav.search = 'regime=securities';
    rerender();
    await screen.findByRole('button', { name: 'Regulation', pressed: true });
    nav.search = 'group=none&regime=securities';
    rerender();
    await waitFor(() => expect(box('obl-research-payments')).not.toBeNull());
    expect(box('obl-research-payments').checked).toBe(false);
    expect(screen.queryByRole('region', { name: 'Selection' })).toBeNull();
  });

  it('selects and clears every row on the page from the select-all, mixed while only some are', async () => {
    serveBulk([research, adviceOnly]);
    renderScreen(['library.read', 'vocab.manage']);
    await screen.findByText('2 obligations');
    const all = screen.getByRole('checkbox', { name: 'Select all 2 on this page' }) as HTMLInputElement;
    fireEvent.click(box('obl-research-payments'));
    expect(all.indeterminate).toBe(true);
    fireEvent.click(all);
    expect(box('obl-suitability-statement').checked).toBe(true);
    expect(all.checked).toBe(true);
    fireEvent.click(all);
    expect(box('obl-research-payments').checked).toBe(false);
    fireEvent.click(box('obl-research-payments'));
    fireEvent.click(screen.getByRole('button', { name: 'Clear selection' }));
    expect(box('obl-research-payments').checked).toBe(false);
  });

  it('refuses above the cap before calling', async () => {
    vi.stubEnv('NEXT_PUBLIC_BULK_TAGGING_MAX_RECORDS', '1');
    const sent = serveBulk([research, adviceOnly]);
    renderScreen(['library.read', 'vocab.manage']);
    await screen.findByText('2 obligations');
    fireEvent.click(screen.getByRole('checkbox', { name: 'Select all 2 on this page' }));
    const tag = screen.getByRole('button', { name: 'Tag' });
    expect(tag).toBeDisabled();
    expect(tag).toHaveAccessibleDescription('You can tag at most 1 obligations at a time. Clear some rows first.');
    fireEvent.click(tag);
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(sent.filter((s) => s.method === 'post')).toHaveLength(0);
  });

  it('says there is nothing to add when every selected row already carries the tag, with no commit', async () => {
    const sent = serveBulk([research], () => outcome([], ['ob-1']));
    renderScreen(['library.read', 'vocab.manage']);
    await screen.findByText('1 obligation');
    fireEvent.click(box('obl-research-payments'));
    fireEvent.click(screen.getByRole('button', { name: 'Tag' }));
    const dialog = await chooseTag('Cust');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Preview' }));
    await within(dialog).findByRole('heading', { name: 'Nothing to add' });
    expect(within(dialog).getByText('All 1 already carry "Custody".')).toBeTruthy();
    expect(within(dialog).queryByRole('button', { name: /^Tag / })).toBeNull();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(sent.filter((s) => s.path === '/api/v1/taggings/batch' && !isDryRun(s))).toHaveLength(0);
  });

  it.each([
    [422, 'too_many_records', 'Too many at once. Clear some rows and try again.'],
    [422, 'unknown_key', '"Custody" was retired while you were choosing. Pick another tag.'],
    [403, 'permission_denied', 'Your roles no longer include managing vocabularies. Nothing was tagged.'],
  ])('says the server\'s %s %s in its own words', async (status, code, words) => {
    serveBulk([research], () => ({ status, data: { type: 'about:blank', title: 'Refused', status, detail: 'server wording', code } }));
    renderScreen(['library.read', 'vocab.manage']);
    await screen.findByText('1 obligation');
    fireEvent.click(box('obl-research-payments'));
    fireEvent.click(screen.getByRole('button', { name: 'Tag' }));
    const dialog = await chooseTag('Cust');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Preview' }));
    expect(await within(dialog).findByText(words)).toBeTruthy();
    expect(within(dialog).queryByText('server wording')).toBeNull();
  });

  it('offers Try again after a failed commit, and sends the same previewed ids again', async () => {
    let batches = 0;
    const sent = serveBulk([research, adviceOnly], (s) => {
      if (isDryRun(s)) return outcome(['ob-2'], ['ob-1']);
      batches += 1;
      return batches === 1 ? { status: 500 } : outcome(['ob-2'], ['ob-1']);
    });
    renderScreen(['library.read', 'vocab.manage']);
    await screen.findByText('2 obligations');
    fireEvent.click(screen.getByRole('checkbox', { name: 'Select all 2 on this page' }));
    fireEvent.click(screen.getByRole('button', { name: 'Tag' }));
    const dialog = await chooseTag('Cust');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Preview' }));
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Tag 1 obligation' }));
    expect(await within(dialog).findByText('Could not tag the obligations. Nothing was changed.')).toBeTruthy();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Try again' }));
    await screen.findByText('"Custody" added to 1 obligation. 1 already carried it.');
    const bodies = sent.filter((s) => s.path === '/api/v1/taggings/batch' && !isDryRun(s)).map((s) => s.body);
    expect(bodies).toEqual([
      { tagKey: 'custody', subjectType: 'obligation', subjectIds: ['ob-2', 'ob-1'] },
      { tagKey: 'custody', subjectType: 'obligation', subjectIds: ['ob-2', 'ob-1'] },
    ]);
  });

  it('filters by one of the bank\'s tags by key, and says so when no obligation carries it', async () => {
    serveBulk([research]);
    const rerender = renderScreen(['library.read']);
    await screen.findByText('1 obligation');
    const tags = within(await openFilters()).getByRole('group', { name: 'Our tags' });
    fireEvent.click(await within(tags).findByRole('button', { name: 'Custody' }));
    expect(nav.replace).toHaveBeenCalledWith('/inventory?group=none&tenantTag=custody');
    fireEvent.click(screen.getByRole('button', { name: 'Done' }));

    const sent = serveBulk([]);
    nav.search = 'group=none&tenantTag=custody';
    rerender();
    expect(await screen.findByText('No obligations carry this tag')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Clear our tags' })).toHaveAttribute('href', '/inventory?group=none');
    expect(sent.find((s) => s.path === '/api/v1/obligations')?.params).toMatchObject({ tenantTag: ['custody'] });
    expect(queryOf(filtersFrom(new URLSearchParams('tenantTag=custody')))).toEqual({ tenantTag: ['custody'] });
  });

  it('says in the sheet that the bank has no tags of its own yet', async () => {
    serveBulk([research], undefined, []);
    renderScreen(['library.read']);
    await screen.findByText('1 obligation');
    const tags = within(await openFilters()).getByRole('group', { name: 'Our tags' });
    expect(await within(tags).findByText('No tags of our own yet')).toBeTruthy();
    expect(within(tags).queryAllByRole('button')).toEqual([]);
  });

  it('counts only the selected rows that are on the page', () => {
    expect(selectedInView(new Set(['ob-1', 'gone']), [research, adviceOnly]).map((o) => o.id)).toEqual(['ob-1']);
  });
});

// c8-ui-inventory-overlay (REG-01, REG-02, INV-03): the bank's register overlay on the row,
// through register-presentation, and as filters kept in the URL.
describe('the register overlay on the inventory', () => {
  beforeEach(() => {
    resetApiForTests();
    nav.search = 'group=none';
    nav.replace.mockReset();
    window.history.replaceState(null, '');
  });

  const owned: Obligation = {
    ...research,
    id: 'ob-owned',
    applicability: 'applies',
    complianceStatus: { key: 'partly_compliant', kind: 'partly', label: 'Partly compliant' },
    firstLineOwner: { id: 'u-7', name: 'Johan Berg' },
    ownerTeam: { key: 'retail_compliance', kind: null, label: 'Retail compliance' },
  };
  const pills = (obligation: Obligation) => pillsOf(obligation, t).map((pill) => [pill.label, pill.tone]);

  it('puts applicability and compliance status in their slots, after the level and before the open changes, each toned by its kind', () => {
    expect(pills(owned)).toEqual([
      ['FFFS 2017:2', 'brand'],
      ['Applies', 'positive'],
      ['Partly compliant', 'warning'],
      ['1 open change', 'notice'],
      ['Research', 'brand'],
      ['Custody', 'information'],
    ]);
    expect(pills({ ...owned, binding: false, complianceStatus: { key: 'gap', kind: 'gap', label: 'Gap' } }).slice(0, 4)).toEqual([
      ['FFFS 2017:2', 'brand'],
      ['Guidance', 'information'],
      ['Applies', 'positive'],
      ['Gap', 'negative'],
    ]);
  });

  it('says a duty does not apply with no status beside it, and never marks a change waiting for approval', () => {
    const labels = pillsOf({ ...owned, applicability: 'not_applicable', complianceStatus: null, openChangeCount: 0 }, t).map((pill) => pill.label);
    expect(labels).toEqual(['FFFS 2017:2', 'Does not apply', 'Research', 'Custody']);
    expect(labels.join(' ')).not.toMatch(/pending|approval/i);
  });

  it('leaves the columns empty for a duty the bank has not answered, as for a bank with no entries', () => {
    expect(pillsOf(research, t).map((pill) => pill.key)).toEqual(['instrument:fffs-2017-2', 'open-changes', 'library-tag:research', 'tenant-tag:custody']);
    expect(metaOf(research, t, defaultFormatContext)).toEqual(['Advice, Portfolio management', 'Version 2, from 1 Oct 2026', 'Verified 30 Jun 2026']);
  });

  it('ends the meta line with the first-line owner and the owning team', () => {
    expect(metaOf(owned, t, defaultFormatContext).slice(-2)).toEqual(['Johan Berg', 'Retail compliance']);
    expect(metaOf({ ...owned, firstLineOwner: null }, t, defaultFormatContext).at(-1)).toBe('Retail compliance');
  });

  it('keeps "Private to us" first and the bank\'s tags last beside the overlay', () => {
    expect(pillsOf({ ...owned, privateToUs: true }, t).map((pill) => pill.label)).toEqual(['Private to us', 'FFFS 2017:2', 'Applies', 'Partly compliant', '1 open change', 'Research', 'Custody']);
  });

  it('reads the overlay filters from the URL as keys, refuses an applicability it does not know, and sends them to the read', () => {
    const filters = filtersFrom(new URLSearchParams('applicability=applies&complianceStatus=gap&owner=u-7&ownerTeam=retail_compliance'));
    expect(filters).toMatchObject({ applicability: 'applies', complianceStatus: 'gap', owner: 'u-7', ownerTeam: 'retail_compliance' });
    expect(filtersFrom(new URLSearchParams('applicability=pending')).applicability).toBe('');
    expect(searchOf('regulation', filters)).toBe('applicability=applies&complianceStatus=gap&owner=u-7&ownerTeam=retail_compliance');
    expect(queryOf(filters)).toEqual({ applicability: 'applies', complianceStatus: 'gap', owner: 'u-7', ownerTeam: 'retail_compliance' });
    expect(isNarrowed(filtersFrom(new URLSearchParams('ownerTeam=cards')))).toBe(true);
    expect(isNarrowed(filtersFrom(new URLSearchParams('')))).toBe(false);
  });

  const vocabRow = (key: string, kind: string | null, label: string) => ({ key, kind, label, labels: { en: label }, usageNote: '', sortOrder: 1, active: true, isSystem: true, isDefault: false, usageCount: 1, extra: {} });
  /** The inventory's reads with the bank's own statuses, people, teams and tags. */
  function serveOverlay() {
    return installAdapter((request) => {
      if (request.path === '/api/v1/obligations') return { status: 200, data: { items: [owned], total: 1 } };
      if (request.path === '/api/v1/instruments') return { status: 200, data: { items: [fffs], total: 1 } };
      if (request.path === '/api/v1/me') return { status: 200, data: { user: { id: 'u1', name: 'Sara', locale: 'en' }, tenant: { timezone: 'Europe/Stockholm' }, permissions: [], enrolmentPending: false } };
      if (request.path === '/api/v1/taxonomy/terms') return { status: 200, data: { items: [], total: 0 } };
      if (request.path === '/api/v1/tenant/footprint') return { status: 200, data: footprint };
      if (request.path === '/api/v1/reference/people') return { status: 200, data: [{ id: 'u-7', name: 'Johan Berg' }, { id: 'u-8', name: 'Sara Lindqvist' }] };
      if (request.path === '/api/v1/vocab/compliance_status') return { status: 200, data: [vocabRow('gap', 'gap', 'Gap')] };
      if (request.path === '/api/v1/vocab/team') return { status: 200, data: [vocabRow('retail_compliance', null, 'Retail compliance')] };
      if (request.path === '/api/v1/vocab/tenant_tag') return { status: 200, data: [vocabRow('custody', null, 'Custody')] };
      return { status: 200, data: [] };
    });
  }
  const BANK_LISTS = ['/api/v1/vocab/compliance_status', '/api/v1/vocab/team', '/api/v1/reference/people', '/api/v1/vocab/tenant_tag'];

  it('offers the bank\'s own statuses, people and teams in the sheet, and stores the key or the member id in the URL', async () => {
    nav.search = 'group=none&asOf=2026-09-16';
    const sent = serveOverlay();
    renderIn(<InventoryScreen />);
    await screen.findByText('1 obligation');
    // The filter row is the search and the Filters button: no list of the bank's is read with the page.
    expect((document.querySelector('[data-inventory-filters]') as HTMLElement).querySelectorAll('select')).toHaveLength(0);
    expect(sent.filter((request) => BANK_LISTS.includes(request.path))).toEqual([]);

    const sheet = await openFilters();
    const applies = within(sheet).getByRole('group', { name: 'Applies to us' });
    expect(within(applies).getAllByRole('button').map((chip) => chip.textContent)).toEqual(['Applies', 'Does not apply', 'Not assessed']);
    fireEvent.click(within(applies).getByRole('button', { name: 'Does not apply' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none&asOf=2026-09-16&applicability=not_applicable');
    fireEvent.click(await within(within(sheet).getByRole('group', { name: 'Compliance status' })).findByRole('button', { name: 'Gap' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none&asOf=2026-09-16&complianceStatus=gap');
    // The owner is a long list, so it has a find field like Instrument.
    const owner = within(sheet).getByRole('group', { name: 'Owner' });
    await within(owner).findByRole('button', { name: 'Johan Berg' });
    fireEvent.change(within(owner).getByRole('searchbox', { name: 'Find a person' }), { target: { value: 'joh' } });
    expect(within(owner).getAllByRole('button').map((row) => row.textContent)).toEqual(['Any owner', 'Johan Berg']);
    fireEvent.click(within(owner).getByRole('button', { name: 'Johan Berg' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none&asOf=2026-09-16&owner=u-7');
    fireEvent.click(await within(within(sheet).getByRole('group', { name: 'Owning team' })).findByRole('button', { name: 'Retail compliance' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none&asOf=2026-09-16&ownerTeam=retail_compliance');
    fireEvent.click(await within(within(sheet).getByRole('group', { name: 'Our tags' })).findByRole('button', { name: 'Custody' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none&asOf=2026-09-16&tenantTag=custody');
    fireEvent.click(within(sheet).getByRole('button', { name: 'Done' }));

    // The row itself: the overlay's pills and its owner and team.
    const link = document.querySelector('[data-obligation="obl-research-payments"]') as HTMLElement;
    expect(within(link).getByText('Johan Berg')).toBeVisible();
    expect(within(link).getByText('Partly compliant')).toHaveAttribute('data-pill', 'warning');
    expect(sent.filter((request) => request.path === '/api/v1/obligations').at(-1)?.params).toEqual({ asOf: '2026-09-16', limit: 20, offset: 0 });
  });

  it('shows each of the bank\'s set filters as a chip with its label, reading only the lists it names', async () => {
    nav.search = 'group=none&applicability=applies&complianceStatus=gap&owner=u-7&tenantTag=custody';
    const sent = serveOverlay();
    renderIn(<InventoryScreen />);
    await waitFor(() =>
      expect([...document.querySelectorAll('[data-set-filter]')].map((chip) => chip.textContent)).toEqual(['Applies', 'Gap', 'Johan Berg', 'Custody']),
    );
    expect(sent.some((request) => request.path === '/api/v1/vocab/team')).toBe(false);
    fireEvent.click(screen.getByRole('button', { name: 'Remove the Compliance status filter, Gap' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none&tenantTag=custody&applicability=applies&owner=u-7');
    fireEvent.click(screen.getByRole('button', { name: 'Clear filters' }));
    expect(nav.replace).toHaveBeenLastCalledWith('/inventory?group=none');
  });

  it('asks for the filtered view the URL names, and says nothing matches with the offer to show all items', async () => {
    nav.search = 'group=none&applicability=applies&ownerTeam=cards';
    const sent = serve({ items: [], total: 0 });
    renderIn(<InventoryScreen />);
    expect(await screen.findByText('No obligations match')).toBeVisible();
    expect(sent.find((request) => request.path === '/api/v1/obligations')?.params).toMatchObject({ applicability: 'applies', ownerTeam: 'cards' });
    expect(screen.getByRole('link', { name: 'Show all items' })).toHaveAttribute('href', '/inventory?group=none&scope=all&applicability=applies&ownerTeam=cards');
  });
});
