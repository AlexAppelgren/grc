# library — Inventory (the shared library)

> **App spec.** Source: `PRD.md` Module INV (INV-01–INV-08, AC-INV1, AC-INV2), playbook 4.3
> and 14, D-11, D-12.
> The PRD is the source of truth; on any conflict the PRD wins. Update this
> file whenever the PRD version bumps or a feature lands.

## 1. Business / user context

The library holds sourced public facts shared by every tenant: jurisdictions,
languages, authorities, instruments with their lineage, the provision tree with
verbatim text, and obligations broken out of instruments with a plain-language
duty, duty type, scope facets, trigger, retention, sanction exposure and
provenance. Nothing here carries a `tenant_id` and nothing is written outside a
`library_write()` fence: content changes only through approved proposals, and
the re-verification stamp is the single exception.

Nothing is overwritten. Summaries and legal text are version rows with
effective dates, which is what makes "as of" reads and "show what changed"
possible. Text lives in its original language with translations as rows and
machine translations labelled. Two kinds of text carry that flag and mean different
things by it. The law's own words are a provision's text, whose original is the
language the authority published the rule in and whose wording governs; an
obligation's title and summary and an instrument's summary are bleqq's plain words
about the rule, whose original is only the language bleqq wrote them in. The
obligation read carries both: its `summary` and `translations`, and the words of each
provision it cites in `provisions[].texts` (INV-S20). A cited provision is read as the
provision tree reads it: one whose instrument the caller may not read (one outside a bank's
own agent's entry, or a bank's own instrument to a support session) is left out of
`provisions` altogether, reference included, as related obligations already are.
The provision tree gives every version of every provision the same list,
`versions[].texts` (INV-S23, D-142): every language the version holds, the original
first, then by language key; a text the authority itself published in a second
language (Finland's Swedish beside its Finnish) carries neither flag. Its `text` stays
the one of them picked for the reader's language order.

Labelling covers who confirmed a fact, not only who wrote it. Since PRD 0.4
(D-62, ADR 0054) the proposal that applies a record may have been confirmed by
an independent agent rather than a person, so the record carries
machine-confirmed provenance — `verified_origin`, the proposing agent and the
confirming agent — and never reads as verified by a person until a person
verifies it. The re-verification stamp of INV-06 stays a person's act and is
still the single exception to the proposal door.

A standard within the sector scope is an instrument like any other, one per
edition, and the library holds only its public facts plus exactly one duty to
conform written in our own words. Its licensed text, clause and control titles
and any paraphrase of them stay out: a check at proposal creation, at a
reviewer's correction and at apply refuses them, and a database trigger refuses
a provision under a standard whatever the write path. Every instrument carries
a regime, which is the sector boundary.

A bank's own instruments, obligations and sources are tenant content, not
library content: a compliance officer proposes one and a second person in the
same bank approves it with a passkey under `private_records.approve`, through
the same proposal table, apply code and four-eyes constraint. Platform staff
never see or approve them, and no owned row or child of one is indexed,
embedded, reranked or sent to a model (D-57, ADR 0050).

Deliberately simplified for R1: the provision tree is Should, and tenant-private
instruments from a bank's own sources wait for R3. The R1 library is seeded from
the prototype's sample data.

PRD 0.7 (D-89, Alex 2026-09-24; details answered by default in D-91, ADR 0059,
`docs/plans/briefs/SCOPE_ITEMS.md`) adds group OWN, the bank's own regulations. Alex's
words:
"an agent can always add things to the library, and then another agent can verify it, its then up to the tenant to decide if they want to use it or not",
and
"The previously called 'footprint' can not be agent managed, only a tenant admin can add things that the agents should look out for or regulations that apply to them".
D-89 decides that a bank's people may add to its regulatory scope
a regulation or area the shared library does not yet cover, that the bank's own agents
research it and fill the bank's own library zone with regulation and control inventories
as proposals, and that the bank's people approve or reject them the way the shared queue
works. Here that means OWN-04 and INV-07, which moves from R3 (Could) to R2 (Must) as
OWN's minimum and no longer rests on a bank's own sources (those stay WAT-06, R3): the
bank's own instruments and obligations read "Private to us" and only to that bank, are
never indexed, never a model input, never read by an agent access credential and never
shown in a support session, and nothing changes automatically when the shared library
later covers the same regulation. This supersedes the R1 note above that tenant-private
instruments wait for R3.

## 2. Requirements

Priority: MoSCoW (PRD §6). Status: `pending` | `in_progress` | `built` | `verified`.

| ID | Requirement (condensed; full text in PRD) | Priority | Release | Status | SEB edition |
|----|----|----|----|----|----|
| INV-01 | Instruments with level (a standard's level says so), binding force, official reference, ELI where available, jurisdiction (International for standards bodies), authority, a regime, in-force dates and lineage | M | R1 | built | kept |
| INV-02 | Provision tree with verbatim text versions, in-force dates and transitional notes; never for a standard, whose text is licensed | S | R1 | built | kept |
| INV-03 | Obligations: plain-language duty, duty type, scope facets, trigger, retention, sanction exposure, provenance, related obligations | M | R1 | built | kept |
| INV-04 | Versioned summaries with effective dates, "as of" reads and a sentence-level diff | M | R1 | built | kept |
| INV-05 | Text in the original language plus translations, machine translations labelled | M | R1 | built | kept |
| INV-06 | Source link and last-verified date on every record, and a "this looks wrong" report | M | R1 | built | kept |
| INV-07 | Tenant-private instruments and obligations, proposed by the bank's own agents or its compliance officers and approved inside that bank by a second person; never seen by platform staff, a model, the search index or another tenant (D-57). OWN's minimum; a bank's own private sources are WAT-06, R3 (D-89) | M | R2 | built | kept |
| INV-08 | Standards as instruments, one per edition: publisher, reference, dates, lifecycle, national adoptions as a note, a catalogue link and exactly one conformance duty in our own words carrying the standard's term; no standard text, clause or control title, or paraphrase, anywhere. Built for tests and E2E: the first standard is seeded by `seed_e2e` only until the publishers' terms are cleared (TODO_FOR_alex, legal) | M | R1 | built | kept |
| INV-09 | What a regulation is and what applies: a plain-language summary entered by the `new_instrument_summary` proposal kind (once, never rewritten, a person approves), filed for the baseline from `baseline/summaries/` (D-124); the card's `summary`, `implements` and `implementedBy` (by official number in `implementsNote`) and `obligationCounts` (held, in scope, waiting for review); the screen's short-name heading, level-specific wording and directive explanation | M | R1 | built | kept |
| OWN-04 | The bank's own records read "Private to us", only to that bank; never indexed, never a model input, never agent access (whose answer says how many it left out), never a support session; the register decides them as shared obligations; nothing changes automatically when the library later covers the item (D-89, D-91) | M | R2 | built | kept |

> **Note — the bank's own records (d89-private-records, 2026-09-27).** INV-07 is built: a
> bank's own instrument and obligation are applied from its own queue with the owner the
> proposal carries, read beside the shared library by that bank alone ("Private to us"), and
> never by another bank, the console, an agent access credential or a support session, whose
> lists leave them out and whose addresses answer 404 (`reading.Reader.shared_only`). INV-S9
> and INV-S15 prove it at the integration level. The "Private to us" marker is
> d89-fe-private's; INV-S15's journey (d89-e2e-journey) reads it on the seeded duty's row and
> page and finds nothing at its address from tenant B, so OWN-04 is `built`.

> **Note — machine translations (D-129, 2026-11-09).** INV-05's translations now reach every
> content language: the `new_translations` proposal kind adds a shared regulation's or duty's
> title and summary in the languages it lacks, every row machine-made and the original kept,
> filed by the platform agent `library-translator` and approved by a person (PRO-S19). The
> regulation card's `GET /instruments/{id}` lists its name and summary per language
> (`nameTranslations`, `summaryTranslations`), and the card offers each language with the
> original marked and a machine translation labelled, as the duty card does.

> **Note — what the standard clauses still lack (2026-09-23).** Built: the `standard`
> instrument level with its tier-one kind (D-37), the seeded International jurisdiction of
> kind `international`, left out of the footprint mirror (D-38), `instrument.regime` NOT
> NULL with every seeded regime a term of the `regime` dimension (D-39), and the database
> refusing a provision under a standard on every path a row takes there (D-35, library
> 0008): a provision inserted under, or moved to, a standard or an instrument the writer
> cannot see; an instrument holding provisions moved onto a standard level; and an existing
> level given the kind `standard` while provisions sit under it, and the screens that read
> "Standard" in the binding slot and "licensed" in the tree, walked by INV-S11's journey
> (std-journeys). The `new_instrument` proposal refuses a regime from another dimension with
> 422 `not_a_regime` at creation, over a reviewer's correction and at apply (INV-S12,
> green). Missing, so INV-01, INV-02 and INV-08 stay in progress: the
> ISO/IEC 27001:2022 edition with its one conformance duty is seeded for tests and E2E only
> (`fixtures/e2e_standard.json`, loaded by `seed_e2e` and never by `seed_demo`), linked to
> the standard's term, which a new database files active (watch-standards) and `seed_e2e`
> switches on where it was held (D-85), until Alex
> answers the legal question in `docs/TODO_FOR_alex.md`; and the proposal checks
> of D-35 at creation, at a reviewer's correction and at apply (422 `licensed_text`,
> `one_conformance_obligation`, `standard_term_required`, AC-INV2).

## 3. Acceptance criteria (from PRD, condensed)

- **AC-INV1** "As of" a date returns the version in force on it (the latest
  effective date on or before the date), and the diff shows what changed between
  two versions at sentence level.
- **AC-INV2** A provision or provision-version proposal under a standard is
  refused at creation, through `POST /proposals` and the agent API, with 422
  `licensed_text`. A provision row under a standard is refused by the database.
  The Ask evaluation row about a standard's control expects "no answer", and it
  gates the release.
- **Playbook 4.3:** library tables carry no `tenant_id`; instruments, provisions
  and obligations carry an immutable key; legal dates are plain dates with a
  precision (day, month, quarter, year), never timestamps; every model output
  and translation is labelled until a person confirms.
- **Pill contract:** the obligation row shows instrument, "Guidance, comply or
  explain" when not binding, applicability, compliance status if it applies,
  "N open changes"; library tags render as `brand` pills after the flags. No change to
  applicability waits for approval (D-75), so the row carries no such pill.

## 4. Test scenarios (Gherkin)

Integration scenarios live in `tests_scenarios.py`; E2E scenarios in
`frontend/tests/e2e/library.journey.spec.ts`. Each test carries its scenario ID.
Stubs stay skipped until the feature lands; never delete a scenario without
updating this file.

### INV-S1 — An instrument carries its identity, dates and lineage `@integration` `@e2e` (INV-01)
```gherkin
Given the seeded instrument "FFFS 2017:2" from the Swedish FSA
Then it holds level, binding force, official reference, ELI, jurisdiction SE, authority, a regime, in-force date with precision and the instrument it amends
And the API returns the binding level as key, kind and label
And the instrument screen shows the short name as a brand pill, the regime as information and "Guidance, comply or explain" only when it is not binding and the level kind is not standard
And the screen lists its obligations first and its provisions under them, each related instrument in its lineage is a link to its own page, and Back leads to the inventory grouped by regulation
And the record carries no tenant_id and is readable by every tenant
```

### INV-S16 — A regulation says what it is and what applies `@integration` `@e2e` (INV-09)
SEB edition reads: Read "bleqq" as SEB's library team: the summary is the library team's wording.
```gherkin
Given the EU directive "Directive 2002/47/EC" with a summary, and the Swedish act "SFS 2004:46" whose implementsNote names Directive 2002/47/EC
When a reader opens the directive's card
Then it carries the summary, the Swedish act among the laws that implement it, opened in place on its page, and no duties of its own
And the summary, bleqq's wording, names its languages only and never reads "original"; the name under the short name is the authority's own in the reader's language before a machine translation
And the act's card names the directive among what it implements, and an act numbered 2002/470 is never matched
And the counts of duties held and in scope are those GET /obligations answers for the same regulation, with new duties waiting for review counted apart
And a regulation's page says those counts before its list of duties, and names the duties by the level of the regulation
When a second summary of the same regulation is proposed
Then it is refused with duplicate_key, and an agent cannot approve one: a person does
```

### INV-S2 — The provision tree holds verbatim text versions `@integration` `@e2e` (INV-02)
```gherkin
Given an instrument with chapters, sections and paragraphs, whose level kind is not standard
When a provision's text is replaced by an amendment in force on 2026-11-01
Then a new text version row exists with that effective date and a transitional note
And each version in the tree carries its own text in every language it holds, the original first, beside the one picked for the reader (INV-S23)
And the tree screen shows the current text as the rule's own words: in the reader's language when the version holds it, else English, else the original, a chip per language, and above it "Swedish, original", "Machine translation from Swedish. The original is authoritative." or, for the authority's own second language, "Swedish, official text"
And "Show what changed" opens the diff in the language shown, labelled the same way
```

### INV-S3 — An obligation states the duty and its facets `@integration` `@e2e` (INV-03)
```gherkin
Given a seeded obligation
Then it holds a plain-language duty, a duty type key, scope facet terms, a trigger, retention, sanction exposure, provenance to its provision and related obligations
And the obligation header shows instrument, regime and binding level in that order, then the bank's weakest compliance status beside them, and reads "Standard" in the binding slot when the level kind is standard
And the instrument in the header links to the regulation's own page
And the scope block shows one brand pill per term, "All services" when every service is selected and "Not client-specific" when the client list is empty
```

### INV-S4 — "As of" returns the version in force on a date `@integration` `@e2e` (INV-04, AC-INV1)
```gherkin
Given an obligation with summary versions effective 2025-01-01 and 2026-10-01
When a user reads it as of 2026-06-30
Then the 2025-01-01 version is returned
When they read it as of 2026-10-01
Then the 2026-10-01 version is returned
And no version row has been modified since it was written
```

### INV-S5 — The diff between two versions is at sentence level `@integration` `@e2e` (INV-04, AC-INV1)
```gherkin
Given two summary versions that differ in one sentence
When a user opens "Show what changed"
Then the diff marks that sentence as changed and the others as unchanged
And the screen names the two effective dates being compared
```

### INV-S6 — Text exists in the original language with labelled translations `@integration` `@e2e` (INV-05)
SEB edition reads: Read "bleqq" as SEB's library team: the summary is the library team's wording.
```gherkin
Given an obligation whose summary bleqq wrote in sv, so its sv summary row is the one marked original
When a user whose language order is en, sv reads it
Then the en translation of the summary is shown under "Machine-translated from Swedish" until a person confirms it
And the sv summary is one language chip away, named by its language alone, since it is bleqq's wording and never the rule's own, so nothing on the summary reads "original"
And the rule's own words, in the language the authority published them in, are the cited provisions' text (INV-S20)
```

### INV-S7 — Every record has a source link, a last-verified date and a way to report it `@integration` `@e2e` (INV-06)
SEB edition reads: The problem report is created inside SEB and the reader sees it acknowledged. SPEC does not yet say who in SEB may read it; AUD-S5 says what the .NET backend does today.
```gherkin
Given any instrument, provision or obligation
Then the screen shows the source link and "Verified <date>"
When a reader chooses "This looks wrong" and describes the problem
Then a problem report is created inside the reader's own bank and the reader sees it acknowledged
And nobody outside that bank reads it, bleqq included (Alex, 2026-09-19, OWNER_RECOMMENDATIONS item 3)
```

> **Note — the provision's own report.** A provision has no source link or
> "this looks wrong" of its own; both are shown and filed through its
> instrument's card (chunk3-rest T17, T18), because the source, the
> last-verified date and the re-verification stamp all sit on the instrument
> row, never on a provision. A reader who spots a wrong sentence in the tree
> reports it against the instrument that carries it.

### INV-S8 — The re-verification stamp is the only write outside a proposal `@integration` (INV-06)
```gherkin
Given a library editor
When they re-verify a record against its source
Then only last_verified and the verifier change, inside library_write()
And the library fence guard fails on any other module that writes a LibraryModel
```

### INV-S9 — Tenant-private records are visible to their owner only `@integration` (INV-07)
SEB edition reads: The organisation's own record is marked private and reads beside the shared library, and an agent access entry never reads it (404). The steps about tenant B, the console and a support grant go, and SPEC does not say whether SEB's library team may read these records.
```gherkin
Given an obligation tenant A's own agent proposed and a second person in tenant A approved
Then the obligation carries owner_tenant_id A
And tenant A sees it beside the shared library
And tenant B's reads never return it and a direct fetch answers 404
And a platform session, in the console or under a support grant, never returns it either
When tenant B writes a child row under a shared parent, or under tenant A's parent
Then the database refuses it
```

### INV-S10 — Legal dates are plain dates with a precision `@integration` (INV-01, INV-02)
```gherkin
Given an in-force date known only to the quarter
When it is stored
Then the row holds the date and precision "quarter", never a timestamp
And the API and the screen show it as "Q4 2026" in the user's language
```

### INV-S11 — An edition of a standard is an instrument with public facts and no text `@integration` `@e2e` (INV-01, INV-02, INV-08)
```gherkin
Given the instrument "ISO/IEC 27001:2022" at the level "Standard" under the jurisdiction "International" and the authority "ISO/IEC"
Then it holds its official reference, publication date with precision, catalogue link and regime
And the API returns bindingLevel with kind "standard", and a null kind for every other level
And the obligation header and the obligation row show "Standard" in the binding slot, never "Guidance, comply or explain"
And the provision tree reads "The text of this standard is licensed and not held here" with the catalogue link
And the instrument has exactly one obligation and no provision
```

### INV-S12 — Every instrument carries a regime from the regime dimension `@integration` (INV-01, INV-08)
```gherkin
Given an instrument row written without a regime
Then the database refuses it
And every seeded instrument's regime is a term of the regime dimension
When an instrument proposal names a term of the dimension "Service" as its regime and a reviewer approves it
Then the apply answers 422 with code "not_a_regime" and nothing is written
```

### INV-S13 — A private record's text never reaches a model, the index or another bank `@integration` (INV-07)
SEB edition reads: There is no other bank. No chunk, embedding or rerank call carries the text of the organisation's own records, find-similar returns shared records only, and a private change carries no AI-drafted "So what?".
```gherkin
Given tenant A's private instrument, its obligation and their version rows
When the indexer runs and the worker dispatches its outbox events
Then no chunk, embedding or rerank call carries their text
When a member of tenant A asks for similar records, or opens a private change
Then find-similar returns shared records only and the private change carries no AI-drafted "So what?"
```

> **Note — tenant exit is chunk 12's (PRD 0.7).** INV-S13 moves to R2 with OWN, and the
> clause that tenant A's exit deletes its private instruments and obligations with their
> append-only children is split out: it is proven by chunk 12's tenant-exit scenarios, which
> delete every row of the tenant, and not by this R2 stub.

> **Note — how INV-S13 is proven in R2 (d89-no-ai-index).** The indexer's reads skip an owned
> record and every child of it (`search/sources.py`), and the embedder reads shared chunks
> only, in its query as well as by the policy (`search/indexing.py`); find-similar and search
> read `owner_tenant_id IS NULL` the same way (`search/hybrid.py`). A registered change
> belongs to no bank in R2 (a bank's own sources are WAT-06, R3), so "a private change" is a
> change to the bank's own record, and a "So what?" about it could only be a model call about
> that record: `shared/ai.py` refuses any call whose subject is a bank's own instrument,
> obligation or provision, or one its zone cannot read as shared, before a model is asked.
> `search/tests_private_index.py` and `shared/tests_ai_private.py` hold each refusal alone.

### INV-S14 — A record an agent confirmed reads as machine-confirmed `@integration` `@e2e` (INV-05, INV-06, PRO-02)
```gherkin
Given a proposal filed by one agent and approved by an independent agent
When the version is applied
Then the record's provenance names the proposing agent and the confirming agent
And verified_origin is "agent" and no person is named as its verifier
And the screen labels it machine-confirmed, in the same place a person's verification would read
When a person later re-verifies the record against its source
Then the stamp names that person and the machine-confirmed label gives way
```
### INV-S15 — The bank's own records read "Private to us", and nothing changes when the library catches up `@integration` `@e2e` (OWN-04, INV-07, AC-OWN1)
SEB edition reads: The organisation's inventory lists its own record beside the shared library, labelled "Private to us", and an agent access entry's answer leaves it out. The steps about tenant B and a support session go, and nothing links or merges the record when the shared library catches up.
```gherkin
Given an obligation tenant A's own agent proposed for an approved scope item and a second person in tenant A approved
Then tenant A's inventory lists it beside the shared library, labelled "Private to us"
And tenant B's inventory never lists it and its address answers 404
And a support session into tenant A never returns it
When an agent access entry of tenant A asks what applies
Then the answer leaves it out and says how many of the bank's own records it left out
When the shared library later approves an instrument with the same official reference
Then tenant A's own record, its register rows and its label are unchanged, and nothing links or merges them automatically
```
### INV-S17 — The inventory narrows to one country or several `@integration` `@e2e` (SRC-02, FP-04, INV-01)
```gherkin
Given duties of instruments filed under the European Union, Sweden, Denmark and Norway
When a reader lists the inventory with the jurisdiction "se"
Then only the Swedish duties come back, and the Union duty that reaches Sweden does not
When the reader names "se" and "no"
Then the Swedish and the Norwegian duties come back, either one being enough
And "eu" alone lists only the Union duty
And a key no jurisdiction has matches nothing, while more than 20 keys or a key longer than 80 characters is refused with validation_error
And on the screen Country is the first filter in the sheet, each chosen country is its own chip, and removing one keeps the rest
```
### INV-S18 — A pill names an instrument in one to three words `@integration` (INV-01, INV-09)
```gherkin
Given an instrument whose short name is "Bekendtgørelse om god skik for finansielle virksomheder" and whose reference is "BEK nr 330 af 07/04/2016"
When a reader lists its duties, opens one of them or opens the instrument
Then each names the instrument "BEK 330/2016", and the instrument's name still reads in full on its card
And an instrument whose short name is three words or fewer, such as "FFFS 2017:2", keeps it
And the short name the library holds is unchanged, so a proposal still carries and shows it
```
### INV-S19 — A directive's national laws carry their duty counts, and a duty names its regulation by id `@integration` (INV-09, INV-01)
```gherkin
Given the EU directive "Directive 2013/36/EU", the Swedish act "SFS 2004:297" whose implementsNote names it and which holds two duties, one of them outside the reader's scope, and the Danish act "LBK 406" that names it and holds none
When a reader opens the directive's card
Then each law that implements it carries the duties the library holds under it and how many fall in the reader's scope: two and one for the Swedish act, none for the Danish
And those are the totals GET /obligations answers for that law, with footprint all and by default
And the directive's own counts stay zero, because its duties sit under the national laws
When the reader lists the Swedish act's duties, opens one of them or reads an instrument's lineage
Then each names the regulation by the id GET /instruments/{id} opens, and a lineage entry names the other instrument, never the card's own
```

### INV-S21 — A directive opens its national laws in place, with their obligations `@e2e` (INV-09)
```gherkin
Given an EU directive with no duties of its own, implemented by a Swedish law with duties in the bank's scope and a Norwegian law with none in it
When a reader opens the directive's page
Then it says a directive binds the member states, and how many duties the national laws the library holds carry and how many fall in the reader's scope
And the Swedish law comes first and open, with its first page of duties in scope and a link to all of them on its own page
And the Norwegian law comes after it, closed, and reads its duties only once opened
And the page never claims the laws listed are every law that implements the directive
```

### INV-S20 — An obligation shows the words of the rule it comes from, in the language they were published in `@integration` (INV-02, INV-05, AC-INV3)
SEB edition reads: Read "bleqq" as SEB's library team: the summary is the library team's wording.
```gherkin
Given a Swedish ordinance whose two sections were published in Swedish, each with an English machine translation
And an obligation under it citing both sections, whose plain-words summary bleqq wrote in English
When a reader opens the obligation
Then each cited section carries its words in every language its version in force holds, the original first
And the Swedish text is marked original and the English text is marked machine
And the summary is still returned as before, English marked as the language bleqq wrote it in
And an obligation citing no provision returns an empty list of provisions
```

### INV-S22 — A reader sees the rule's own words beside the summary, each labelled for what it is `@e2e` (INV-02, INV-05, AC-INV3)
SEB edition reads: Read "bleqq" as SEB's library team: the summary is the library team's wording.
```gherkin
Given an obligation whose plain-words summary bleqq wrote in sv, citing a section the authority published in sv with an en machine translation
When a reader whose interface language is en opens the obligation
Then "In plain words" shows bleqq's summary, its language chips naming each language and none of them "original"
And "The rule's own words" follows it: the section's reference, the regulation's short name and the section's place in it with its chapter, linking to its regulation's page, its heading, and its en text under "Machine translation from Swedish. The original is authoritative."
When the reader chooses the "Swedish, original" chip
Then the section's sv text shows under "Swedish, original"
And a text the authority published in a second official language reads "<Language>, official text", a provision whose wording the library does not hold yet says so in one line beside the source link, and an obligation citing no provision shows no such block
And the regulation's short name in the page's head links to the regulation's own page
```

### INV-S23 — The provision tree gives every language of a provision's text `@integration` (INV-02, INV-05)
```gherkin
Given a Swedish act whose section was published in Swedish, with an English machine translation, in two versions
And a Finnish act whose section was published in Finnish and by the authority itself in Swedish, with an English machine translation
When an English-speaking reader opens either act's provision tree
Then every version of each section carries its own words in every language it holds, the original first and then by language key
And the Swedish and the Finnish texts are marked original, the English ones machine, and the authority's own Swedish text neither
And each version's text is still the one picked for the reader, English here, and a Swedish-speaking reader is picked the Swedish
And a version holding no text carries an empty list and no text
```

### INV-S24 — The inventory shows each regulation with its obligations in one view `@integration` `@e2e` (INV-01, INV-03, FP-03)
Added for the SEB edition (SPEC 3): the Obligations and Regulations tabs became one view, grouped by regulation unless the reader groups by nothing (Alex, 2026-12-17).
```gherkin
Given the organisation's inventory
When a compliance officer opens Inventory
Then each regulation in the scope is one row that counts its obligations in the library and in the scope, and from the register those not yet decided and the open gaps
And a regulation without obligations still has a row that says so, and the pages count regulations
And one read gives a page of regulations every count, never a read per row
When they open a regulation's row
Then its obligations appear under it as the rows of the obligation list, the first of them with "Show all" leading to the regulation's page when there are more
And the rows in view can be selected and tagged as in the obligation list
And a link to one regulation lists that regulation alone, already open
When they narrow by a filter only an obligation has, such as "Applies"
Then only the regulations with an obligation that applies stay, and each opens to those obligations only
When they group by "None"
Then the address carries group=none and the list is the obligation list, with bulk tagging as before
And an old link to the Regulations tab opens the grouped view
```

### INV-S25 — One search in the grouped inventory finds regulations and their obligations `@integration` `@e2e` (INV-01, INV-03, SRC-01, SRC-02, FP-03)
Added for the SEB edition (SPEC 3): one search box finds both, so a phrase about a duty finds it inside a regulation of hundreds (Alex, 2026-12-18).
```gherkin
Given a regulation of hundreds of obligations, twelve of them about default nudges
When a compliance officer searches "default nudges" in the inventory grouped by regulation
Then every regulation whose reference or name matches is listed, and every regulation with an obligation the hybrid search finds
And the phrase travels in the request's body, never in an address or a request log
And the regulation of the best match comes first, opened in place to its matching obligations only, best first
And a regulation found only by its reference or name starts closed and says so, its matching obligations one click away
And it says how many of its obligations in view match, "12 of its 340 obligations match" when the search found every match, and "At least 12 of its 340 obligations match" with a line saying a more specific phrase or a filter finds the rest when it may have left some out
And the search is the same hybrid search over obligations as the list grouped by "None" runs, so "nudges default", in no title, finds the same twelve
And every filter still narrows the regulations and their matches, a register filter included, and a filter it refuses spends no search
And one read gives the page every regulation and every match, with one search and one model call, never one per regulation
And a link under the matches opens the regulation's page, whose own obligation search runs the same hybrid search for that regulation with the phrase, the scope, the answer and the date carried after the address's # and then cleared from it, and the link says so when the inventory has a filter the page cannot keep
And going back to the inventory shows the same search again
When an obligation matching the phrase lies outside the scope in view, or a filter leaves it out
Then it is neither listed nor counted, and its regulation is not listed for it
And a person without search.use is refused the obligation search, and finds regulations by name as before
```

