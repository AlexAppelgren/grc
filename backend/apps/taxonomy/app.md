# taxonomy — Vocabularies, footprint and languages

> **App spec.** Source: `PRD.md` Module VOC (VOC-01–VOC-09, AC-VOC1–AC-VOC3),
> Module FP (FP-01–FP-05, AC-FP1–AC-FP4), I18N-01, journeys J-5 and J-6, playbook 15 and 17,
> `docs/inputs/INPUT_DELTAS.md` §1 and §3.
> The PRD is the source of truth; on any conflict the PRD wins. Update this
> file whenever the PRD version bumps or a feature lands.

## 1. Business / user context

A new type, status, tag or reason must never need engineering. Every list a
person might extend is rows: library vocabularies the platform curates,
tenant vocabularies a tenant admin manages, and only kinds stay in code. The
abstract `Vocabulary` model (immutable `key`, optional fixed `kind`, labels per
language, `usage_note`, `sort_order`, `active`, `is_system`, `is_default`)
serves pickers, filters, pills and the agents from the same rows.

The footprint is how a bank describes itself once: terms across every
taxonomy dimension. Everything downstream (feed, inventory, roadmap,
briefing, reports) is filtered by it, so changing it has a wide blast radius
and needs a preview, a second person and step-up.

Languages and jurisdictions are data. No column or branch names a country.

Deliberately simplified for R1: tenant sub-statuses, scales, reason lists,
bulk tagging and configuration export come in R2 and R3. In R1 the three tiers,
the vocabulary screen, retire and merge, library changes through proposals,
and the footprint land.

PRD 0.5 adds one more reader of the same rule. An agent access entry (ACC-01,
`apps/agents`) carries departments and products, and its effective scope is their
taxonomy terms **intersected with the tenant footprint**, computed per request
from the footprint table and never from anything the caller sends. That is what
makes "an entry can only narrow" a property of the code rather than a promise.
The matcher is unchanged: `in_footprint` runs a second time with the entry's term
map, and the SQL list queries take a second term array beside the one they
already pass to `taxonomy_in_footprint`. FP-01's rules hold inside it, so an
empty dimension does not restrict and naming no department and no product narrows
nothing (D-70).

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
works. Here that means the scope item (OWN-01): a name, jurisdiction and regime terms, an
official reference where one exists and the public source addresses to research, asked
for through the regulatory scope request under `footprint.request` and approved by a
different person under `footprint.approve` with a passkey. No API key reaches it and no
agent ever writes one, and approving an item widens no term of the scope: it is a thing
the bank's agents look out for, not a term records are matched against.

## 2. Requirements

Priority: MoSCoW (PRD §6). Status: `pending` | `in_progress` | `built` | `verified`.

| ID | Requirement (condensed; full text in PRD) | Priority | Release | Status | SEB edition |
|----|----|----|----|----|----|
| VOC-01 | Every extendable list is rows in three tiers; only kinds are code | M | R1 | built | kept |
| VOC-02 | One vocabulary screen per surface: real pill in light and dark, usage count, inline rename, drag to reorder, retire, merge | M | R1 | built | kept |
| VOC-03 | Create where you use it: "Create" with `vocab.manage`, "Suggest" without, both with a near-duplicate hint | S | R2 | built | kept |
| VOC-04 | Statuses are tenant-defined inside fixed categories; a category never goes empty | M | R2 | built | kept |
| VOC-05 | Tenant scales for compliance status and risk mapped to fixed ordinals | S | R2 | built | kept |
| VOC-06 | Reason lists for dismissal, closure and risk acceptance | S | R2 | built | kept |
| VOC-07 | Library vocabulary changes go through the proposal queue | M | R1 | built | kept |
| VOC-08 | Bulk tagging from list views with preview and one audit entry | S | R2 | built | kept |
| VOC-09 | Tenant configuration is versioned, exportable and importable | S | R3 | pending | kept |
| FP-01 | Footprint across all dimensions; a record matches when every dimension it carries has a term in the footprint; an empty dimension does not restrict, except an opt-in dimension (standards), which matches only what the scope names; an obligation also needs its instrument's regime | M | R1 | built | kept |
| FP-02 | A footprint change previews what it hides and reveals, needs a second person and step-up, one audit event per term. Until hardened, a bank whose only member able to approve is the requester may approve its own request, with the step-up, marked and audited (D-125) | M | R1 | built | kept |
| FP-03 | Feed, inventory, roadmap, briefing and reports respect the footprint, with a visible way to look outside it. R1 covers the feed, inventory, roadmap, briefing and search; reports apply it in chunk 12 | M | R1 | built | kept |
| FP-04 | Markets: each covered country is operating, watching or not followed; operating markets are the footprint's jurisdictions; a record's jurisdiction comes from its instrument or authority and EU rules reach every member country and Norway, and neither the United Kingdom nor Switzerland; watching hides nothing and adds a view | M | R1 | built | kept |
| FP-05 | The regulatory scope suggested from the register facts: the terms the companies' businesses, licences and branches give the group, and each company's licence-bound exclusions; filed as an ordinary change request and approved by a second person with step-up; exclusions narrow only what the register offers for that company (`docs/plans/briefs/PUBLIC_REGISTERS.md`) | S | R3 | built | kept |
| I18N-01 | Content in `en`, `sv`, `da`, `nb`, `fi`, `et`, `lv`, `lt`, `de`, `nl` as translation rows; jurisdictions EU, SE, DK, NO, FI, EE, LV, LT, DE, GB, NL, AT, CH as data (D-145) | M | R1 | built | kept |
| OWN-01 | A scope item (name, jurisdiction and regime terms, official reference, public source addresses) is added through the regulatory scope request: `footprint.request` asks, a different person with `footprint.approve` approves with a passkey; no API key reaches it, approving widens no term, and no agent ever writes one (D-89, D-91) | M | R2 | built | changed (SPEC 2) |
| ACC-02 | An agent access entry's scope is the terms of its departments and products intersected with the tenant footprint, computed per request. It can only narrow; an empty dimension does not restrict; a record outside it answers 404, never a filtered result | M | R2 | built | kept |
## 3. Acceptance criteria (from PRD, condensed)

- **AC-VOC1** An admin adds a change type, a tag and a sub-status with no deploy:
  each appears in pickers, filters, agent vocabulary reads and pills, and
  `openapi.json` is unchanged.
- **AC-VOC2** Retiring a used value keeps history readable and removes it from
  pickers.
- **AC-VOC3** Creating "custody " when "Custody" exists is refused with the near
  match offered (case-insensitive uniqueness, trigram and vector similarity).
- **AC-FP1** Switching off "Advice" previews the obligations and open cases it
  hides, waits for a second person, then hides advice-only obligations and
  changes everywhere.
- **AC-FP2** Turning Denmark on in the jurisdictions previews the change and waits
  for a second person with step-up, and EU rules keep showing with Denmark;
  operating in Norway alone shows EU rules too; watching Norway is one audited
  write that changes no default view, and no market key appears in a URL.
- **AC-FP3** A tenant whose regulatory scope names no standard sees no standard's
  obligations or changes, and its case for such a change is created with
  `footprintMatch` false. After an approved change adding the standard it sees
  them. A law's obligation or change never carries a standard term.
- **AC-FP4** Once Example Bank AB's companies are read from the registers, the
  regulatory scope suggests the legal-entity types they hold, Sweden, Denmark and Norway as
  markets from their countries and the bank's branches, and for Example Fonder AB the
  exclusion of banking, insurance and payments; a dimension in which they hold every
  licence-bound term stays open. Filing it waits for a second person with step-up; once approved, a rule tagged
  only payments is offered in the register for Example Bank AB and not for Example Fonder AB,
  an AML rule for both. A re-read that finds a new licence changes no term until approved.
- **On screen this section is "Regulatory scope"** (PRD glossary). In the code, the
  API paths, the permission keys and the route the word stays `footprint`.
- **Playbook 15 rules:** retire, never delete, showing the usage count first;
  merge re-points duplicates in one audited transaction; system rows can be
  relabelled but not removed; every list keeps a default; the API returns `key`
  and `kind`, never an enum of values; filters, saved searches, reports, webhooks
  and exports store keys.

## 4. Test scenarios (Gherkin)

Integration scenarios live in `tests_scenarios.py`; E2E scenarios in
`frontend/tests/e2e/taxonomy.journey.spec.ts`. Each test carries its scenario ID.
Stubs stay skipped until the feature lands; never delete a scenario without
updating this file.

### VOC-S1 — Extendable lists are rows in three tiers and kinds stay in code `@integration` (VOC-01)
SEB edition reads: There is no row-level security. Every tier 3 list is the organisation's own vocabulary.
```gherkin
Given the vocabulary registry
Then every list in INPUT_DELTAS §1 tier 2 is a library vocabulary and every tier 3 list a tenant vocabulary under row-level security
And the only enums in code are those in the tier-one allowlist, each with a reason
And the kinds-only guard fails on any TextChoices, Postgres enum or generated union outside the allowlist
```

### VOC-S2 — An admin adds a change type, a tag and a sub-status without a deploy `@integration` `@e2e` (VOC-01, AC-VOC1)
```gherkin
Given a library editor and a tenant admin with vocab.manage
When the editor's proposal adds the change type "Supervisory statement" and the admin adds the tag "Custody" and the sub-status "Waiting for legal" under the category assessing
Then each appears in its picker, its filter, the agent vocabulary read and as a pill of the slot's tone
And the exported openapi.json is byte-identical to before
```

### VOC-S3 — The vocabulary screen renders the real pill with usage count, rename and reorder `@integration` `@e2e` (VOC-02)
```gherkin
Given a tenant admin on the vocabulary screen for tags
Then each row renders as the real pill in the current theme with its usage count
When they rename "Custody" to "Custody services" inline
Then every record that carried the key shows the new label and no record changed
When they drag "Custody services" above "Advice"
Then sort_order is stored and the picker follows it
```

> **Note — what a library list counts and what its merge moves.** Every library list that
> a library or watch record references names those columns as `links` in
> `registry.py`: `instrument_level` (instruments), `provision_kind` (provisions),
> `duty_type` (obligations), `library_tag` (obligation tags), `relation_type` (instrument
> and obligation relations, so "Amends" on FFFS 2026:11's relation to FFFS 2017:2
> counts), `change_type` and `urgency` (changes; a bank's own case urgency is a tenant
> row and neither counts nor moves), `source_kind` (sources) and `flag` (change terms).
> The usage count, the merge preview and the approved merge read the same links, so the
> preview's `repointed` is the number that moves. An approved merge moves the current
> link rows inside the approval's transaction (library rows in `proposals/apply.py`,
> watch rows through `watch/write.py`'s door), drops a row whose twin already carries the
> target, records the moved count per table on the `vocabulary.merged` audit row, and
> leaves the merged-away row retired with its labels, so history still resolves. A
> record the database refuses to move undoes the whole merge and leaves the proposal
> open. Version rows and append-only ledgers are never touched.

### VOC-S4 — Retiring a used value keeps history readable and leaves pickers `@integration` `@e2e` (VOC-02, AC-VOC2)
```gherkin
Given the tag "Custody" is used by four obligations
When the admin retires it
Then the screen showed the usage count 4 before asking to confirm
And the four obligations still render the label
And the picker and the filter no longer offer it
And the row still exists with active false
```

> **Note — what a tenant list counts and what its merge moves (c8-vocab-register-usage).**
> A tenant list names its `links` in `registry.py` like a library list: `tenant_tag`
> (taggings), `compliance_status` (register entries and their entity rows), `risk_rating`
> (entries, entity rows and a gap's severity), `gap_status`, `gap_source` and
> `risk_acceptance_reason` (gaps), `link_kind` (internal items) and `team` (the owner of an
> entry, an entity row, a gap, a licence or an internal item; a member's team; a live
> participant). The count is one query per list and the merge a fixed number of statements
> per table in the request's transaction, with one `vocabulary.merged` audit row naming the
> ids moved and dropped. A record already carrying the kept value keeps one link: a tagging
> or a team membership so doubled is dropped, a participant is stamped removed, and two
> internal items that would share a name refuse the merge (409 `duplicate_key`). A merge
> between two fixed categories (a compliance category, a risk level, a gap state) is 422,
> because it would move a status without the step that moves one. The assessment ledger is
> history and keeps the value it named. A team that owns open work (an entry or entity row,
> a gap not closed, a licence not withdrawn, an active internal item) is not retired, even
> with `confirm`: 409 `open_work` with the counts in `openWork`. A tenant list holds at most
> `TENANT_LIST_MAX_ROWS` rows (422 `list_full`). A register entry (`tenant_obligation`)
> takes a tag like an obligation, read under `register.read`. Tests:
> `tests_vocabulary.RegisterUsage`.

### VOC-S5 — Merging re-points duplicates in one audited transaction `@integration` `@e2e` (VOC-02)
```gherkin
Given the tags "Custody" and "Custody svcs" both in use
When the admin merges "Custody svcs" into "Custody"
Then every record that carried "Custody svcs" now carries "Custody"
And "Custody svcs" is retired
And one audit event records the merge with both keys and the count of records moved
And a failure halfway leaves nothing changed
```

### VOC-S6 — Create where you use it offers Create or Suggest by permission `@integration` `@e2e` (VOC-03)
```gherkin
Given a picker for tags on an obligation
When a holder of vocab.manage types a value that does not exist
Then the picker offers "Create"
When a member without vocab.manage does the same
Then the picker offers "Suggest" and the suggestion lands with the admin
```

### VOC-S7 — A near-duplicate is refused with the near match offered `@integration` `@e2e` (VOC-03, AC-VOC3)
```gherkin
Given the tag "Custody" exists
When someone creates "custody " with trailing space and different case
Then the request answers 409 with code "duplicate_key" and the existing "Custody"
And the screen says the value already exists
When someone creates "Custdy"
Then the request answers 422 with code "near_duplicate" and "Custody" offered
And the screen asks "Did you mean Custody?"
```

### VOC-S8 — Statuses live inside fixed categories and a category never goes empty `@integration` (VOC-04)
```gherkin
Given the case status categories new, assigned, assessing, implementing, signoff, closed, dismissed
When an admin adds "Waiting for legal" under assessing
Then the state machine, the reports and the pill tone read the category only
When the admin retires the last status under assessing
Then the request answers 409 with code "category_empty"
```

### VOC-S9 — Tenant scales map to fixed ordinals and the tone follows the ordinal `@integration` (VOC-05)
```gherkin
Given a tenant compliance scale with "Fully compliant", "Mostly compliant" and "Gap"
When each is mapped to the fixed categories compliant, partly and gap
Then the API returns key and kind for each
And the pill renders positive, warning and negative from the kind, never from the label
```

### VOC-S10 — Reason lists drive dismissal, closure and risk acceptance `@integration` (VOC-06)
```gherkin
Given a tenant reason list for dismissal with "Out of scope" and "Duplicate"
When a compliance officer dismisses a case with the key "out_of_scope"
Then the case stores the key and the screen shows the label
When an agent or a person submits a reason key that does not exist
Then the request answers 422 with code "unknown_key" and the valid keys
```

### VOC-S11 — A library vocabulary change goes through the proposal queue `@integration` `@e2e` (VOC-07)
```gherkin
Given a library editor
When they add a taxonomy term through the console
Then a proposal of kind vocabulary is created instead of a direct write
And the term appears only after a second editor approves it
And the direct write route for library vocabularies does not exist
```

### VOC-S12 — Bulk tagging from a list previews and writes one audit entry `@integration` `@e2e` (VOC-08)
```gherkin
Given a compliance officer with vocab.manage on the obligation list with six rows selected
When they apply the tag "Custody"
Then the preview lists the six obligations and which already carry the tag
When they commit
Then the tag is linked to each obligation and one audit event records the batch with the six ids
```

### VOC-S13 — Tenant configuration is versioned, exportable and importable `@integration` (VOC-09)
SEB edition reads: There is one organisation, so "another tenant" has no meaning. SPEC does not say where an export is imported, and the .NET backend holds neither the export nor the import yet.
```gherkin
Given a tenant's vocabularies, roles, scales and policies
When an admin exports the configuration
Then the export is an open format keyed by immutable keys with a version stamp
When the export is imported into another tenant
Then a dry run lists creates, updates and conflicts before anything commits
```

### VOC-S14 — System rows can be relabelled but not removed, and the API returns key and kind `@integration` (VOC-01)
```gherkin
Given the system urgency row "act_now"
When an admin renames its label to "Act immediately"
Then the label changes and the key does not
When the admin tries to retire it
Then the request answers 409 with code "system_row"
And GET /vocab/urgency returns key, kind and label per language for each row and never an enum
```

### VOC-S15 — J-5: a flag is added, used, rendered as brand, renamed and merged `@e2e` (VOC-01, VOC-02, VOC-07, AC-VOC1, AC-VOC2, J-5)
```gherkin
Given the seeded compliance officer
When they propose the flag "Client money" with a usage note, and a library editor approves it
(flags are a library list, so every change is a proposal; PRD section 6 gives
proposals.create to the compliance officer, not the admin, see TODO_FOR_alex.md)
Then it appears in the change picker, the feed filter and the agent vocabulary read
And it renders as a brand pill on a change
When they rename it and later merge it into another flag
Then every change that carried it still shows a readable history
```

### FP-S1 — A record matches when every dimension it carries has a term in the footprint `@integration` (FP-01)
```gherkin
Given a footprint with the services "Custody" and "Payments" and no client category terms
And an obligation scoped to the service "Custody" and the client category "Retail"
Then the obligation matches, because an empty client category dimension does not restrict
Given an obligation scoped to the service "Advice" only
Then it does not match
Given an obligation with no scope terms at all, under an instrument whose regime is in the footprint
Then it matches every tenant with that regime and its scope block reads "Not client-specific"
Given an obligation carrying a term of an opt-in dimension
Then it matches only a footprint that names that term
```

### FP-S2 — A regulatory scope change previews, waits for a second person and audits per term `@integration` `@e2e` (FP-02, AC-FP1)
SEB edition reads: An approver with footprint.approve approves with a fresh Entra ID step-up, and each term's audit event names the step-up event.
```gherkin
Given a compliance officer with footprint.request
When they choose "Propose a change" and remove "Advice"
Then the preview counts the obligations that would be hidden and any that would appear, and the same for this bank's open cases
And a change request is stored and shown as "Waiting for approval"
When the library changes while it waits
Then the waiting request's preview is counted again against today's library
When an approver with footprint.approve and a fresh step-up approves it
Then advice-only obligations and changes are hidden everywhere
And one audit event per term records the change with the assertion reference
And every decided request — approved, rejected or withdrawn — carries the counts it was decided against, the same ones its decision event holds
```

> **Note — the preview shows counts only.** `footprint_logic.preview_of()` counts
> obligations, never instruments, because a footprint change never hides or reveals an
> instrument row by itself; it only changes which obligations under it a bank can see. Chunk
> 3's rest (T13) taught `reading.obligation_scopes()` to inherit an obligation's scope through
> its instrument's own regime (`reading.instrument_scopes()`, the one footprint rule), so an
> obligation whose instrument's regime narrowed is counted correctly, but the preview's shape
> is unchanged: one `FootprintPreviewCount` for obligations, one for cases, and nothing that
> counts instruments on their own.

### FP-S3 — The requester cannot approve their own footprint change `@integration` (FP-02)
```gherkin
Given a footprint change request created by Anna
When Anna approves it
Then the request answers 409 with code "four_eyes_violation"
And the database check constraint refuses the row on its own
```

### FP-S4 — Every surface respects the regulatory scope and offers a way to look outside it `@integration` `@e2e` (FP-03)
```gherkin
Given a regulatory scope that leaves a term out
When a user opens the feed, the inventory, the roadmap and the briefing
Then the records whose only term in that dimension is the one left out are absent from each
When they choose "Show all items" in the inventory's Scope filter
Then those records appear marked as outside our scope
```
Reports are the note below.

> **Note — the cached verdict.** Two of the four surfaces filter on `change_case.
> footprint_match`, a cached answer written when the case was opened. `apps/cases/matching.py`
> is what keeps it true afterwards: an approved footprint change re-decides that bank's open
> cases, and a change whose scope terms move re-decides every bank's case for it, both on the
> one outbox cursor and both one statement per bank. The scenario above drives that path
> rather than seeding the column, which is what the journey was waiting for.

> **Note — the reports.** The designed scenario named the reports as a fifth surface. Every
> report reads the obligation register (`GET /reports/gaps`, `/reports/overdue-actions`,
> `/reports/summary`), and R1 has no register, so there is no report to open and nothing the
> scope could hide there yet. Chunk 12 builds the reports and proves the scope on them with
> its own scenario. The four surfaces above are every one that exists, and the way to look
> outside the scope is the inventory's, which chunk 3 built: the feed, the roadmap and the
> briefing carry no such switch on purpose, because a person planning work should see the
> work that is theirs (chunk 6 defaults).

> **Note — the journey.** The `@e2e` half walks tenant A's scope as seeded and never
> changes it, because FP-S5 changes that scope and the home and watch journeys read it in
> parallel; dropping Advice and watching records hide is FP-S5's (J-6) and the integration
> half's. The E2E seed leaves pension accounts out of tenant A's scope
> (`EXPECTED_OUTSIDE_SCOPE` in `apps/shared/e2e_seed.py`), so one obligation, the pension
> transfer right, and one change, `chg-e2e-outside-scope`, fall outside it through that term
> alone. The journey finds the change absent from the feed and then marked under "Show
> outside our scope", the obligation absent from the inventory and then marked under the
> same switch, and the change absent from the roadmap and the briefing. The seed-integrity
> guard checks every seeded case's cached verdict against the rule, so a case can no longer
> read as outside on the roadmap while the feed shows its change inside, and it fails when
> a seeded proposal or a named seed record comes to use the outside obligation.

> **Note — the regulations in the inventory.** Chunk3-rest (T17) split the inventory into an
> Obligations tab and an Instruments tab; the SEB edition joins them again into one view,
> grouped by regulation unless the reader groups by nothing (INV-S24). Regulations and
> obligations filter through the same footprint rule (`reading.obligation_scopes()` and
> `reading.instrument_scopes()`, one rule for both kinds, INV-01) and share one Scope filter
> with the same three values (FP-S13), so the scenario above holds unchanged for the grouped
> view: a regulation outside the regulatory scope is absent by default and appears marked as
> outside it when a reader asks to see past the scope.

### FP-S5 — J-6: regulatory scope change with preview and second-person approval `@e2e` (FP-01, FP-02, FP-03, AC-FP1, J-6)
SEB edition reads: The approver approves with a fresh Entra ID step-up. The rest of the journey is unchanged.
```gherkin
Given the seeded compliance officer and approver
When the officer proposes a change removing "Advice", reads the preview and sends it for approval
And the approver approves it with a passkey step-up
Then the inventory no longer lists the seeded advice-only obligation
And the audit log lists one event per term
```

### FP-S6 — One decision per request, and one waiting request per organisation `@integration` (FP-02)
```gherkin
Given a pending regulatory scope change request
When an approver approves it and the requester withdraws it at the same moment
Then exactly one decision lands and the other answers 409 with code "invalid_transition"
And exactly one history row and one audit event exist per term
When two approvals arrive at the same moment
Then only one writes the terms
When a second request is created while one is pending
Then the database refuses the row and the API answers 409 with code "request_pending"
And each per-term audit event names the request that caused it
```

### FP-S7 — Members without scope permissions cannot open the regulatory scope page `@e2e` (FP-02, ADM-01)
```gherkin
Given a reader with neither footprint.request nor footprint.approve
Then the Admin navigation has no "Regulatory scope" entry
When they open /admin/footprint directly
Then the restricted page says the page is not available to them and names the permission
Given an approver who holds footprint.approve only
When they open the page
Then no checkbox and no "Propose a change" action is present
And at a 375 px viewport the page does not scroll sideways
```

### FP-S8 — Turning on a country brings the EU rules that reach it `@integration` `@e2e` (FP-04, AC-FP2)
```gherkin
Given a tenant whose footprint has no jurisdiction, and obligations from EU, Swedish, Danish and Norwegian instruments
And a compliance officer with footprint.request
When they turn on Denmark in the footprint's jurisdictions and choose "Preview"
Then the preview says that the Swedish and Norwegian obligations will be hidden, and hides no EU obligation
When they send it for approval and an approver with footprint.approve and a fresh step-up approves it
Then the request held Denmark only
And the inventory lists the EU and Danish obligations and no Swedish or Norwegian one
And one audit event and one history row are written for the term
```

### FP-S9 — A record's jurisdiction comes from its instrument, and EU rules reach every member country and Norway `@integration` (FP-04, AC-FP2)
```gherkin
Given a footprint whose only jurisdiction is Norway
And one obligation each from an EU, a Norwegian and a Swedish instrument
Then the EU and Norwegian obligations match and the Swedish one does not
And no jurisdiction term is stored for any of them
When a proposal would tag an obligation with a jurisdiction term
Then applying it answers 422
And the SQL function, called unchanged, and the Python rule give the same answers
And the code that decides this names no country and no dimension
```

### FP-S10 — Watching a market is one audited write that hides nothing `@integration` `@e2e` (FP-04, AC-FP2)
SEB edition reads: The organisation operates in Sweden. Watching a market is one audited write with no second person and no step-up, as written.
```gherkin
Given a tenant operating in Sweden and an admin with footprint.request
When they switch on "Watching" for Norway
Then one watched market row and one audit event "markets.watch_added" holding the key only are written, with no second person and no step-up
And the footprint and every default view are unchanged
When Norway is watched again through the API
Then the answer is 409 with code "already_watching"
When they switch "Watching" off for Norway
Then the row is removed and the audit event is "markets.watch_removed"
Given a Reader
When they read the footprint
Then they see which markets are operating and which are watched
And watching one answers 403 with requiredPermission "footprint.request"
```

> **Note — the journeys (tax-market-journeys).** FP-S8's `@e2e` half runs in tenant B,
> whose scope names no jurisdiction: its admin turns Denmark on, the preview counts what it
> hides, B's approver approves with a passkey, and the inventory keeps the EU and Danish
> obligations and drops the Swedish one; it runs serially and restores B's scope on failure
> too. The preview shows counts only, so "hides no EU obligation" and the one audit event
> and history row per term stay with the `@integration` half. FP-S10's `@e2e` half watches
> Norway in tenant A, finds the `markets.watch_added` row holding the key only in the audit
> log, and unwatches. Its read-only view is the approver's, who holds `footprint.approve`
> and not `footprint.request`: a Reader holds neither, so the screen is closed to them
> (FP-S7), and the Reader's 403 on a watch stays with the `@integration` half, as does the
> 409 `already_watching`. With FP-S13 (tax-watched-inventory) and FP-S15 (tax-watched-feed)
> green as well, every FP-04 scenario runs, and FP-04 is built.

### FP-S11 — A market's level is computed, and operating comes first `@integration` (FP-04)
```gherkin
Given a tenant operating in Sweden and watching Norway
When a request to operate in Norway is approved
Then Norway reads as operating, its watch row is untouched, and no watch event is written
When a request to stop operating in Norway is approved
Then Norway reads as watching again
Given Finland was never watched
When a request to operate in Finland is approved and later reversed
Then Finland reads as not followed
```

### FP-S12 — Jurisdiction terms mirror the jurisdiction rows and cannot be proposed `@integration` (FP-04)
```gherkin
Given the seeded jurisdictions: the EU and the twelve home markets from Sweden to Switzerland
Then the jurisdiction dimension holds exactly one term per active jurisdiction, with the same key and labels
And each country the EU's rules reach has the EU's term as parent, Norway's included
And the United Kingdom's and Switzerland's terms have no parent
And the international jurisdiction gets no mirrored term
And GET /tenant/footprint lists thirteen jurisdiction terms
And GET /taxonomy/terms marks exactly those thirteen terms as mirrored
When a proposal adds or renames a term in the jurisdiction dimension
Then it answers 422 jurisdiction_term_mirrored and nothing reaches the queue
When an obligation proposal's scope or a change's terms name a jurisdiction term
Then it answers 422 jurisdiction_term_mirrored and nothing is stored
And the refusal names no dimension and no country
When seed_reference runs a second time
Then nothing changes
```

### FP-S13 — The watched-market view of the inventory shows only what watching adds `@integration` `@e2e` (FP-04)
```gherkin
Given a tenant operating in Sweden with the service "Custody" and watching Denmark
And Danish obligations scoped to "Custody" and to "Advice"
When a user chooses "Markets we watch" in the inventory
Then the Danish "Custody" obligation is listed with "Market we watch: Denmark"
And the Danish "Advice" obligation is absent, because the other dimensions still apply
And no EU or Swedish obligation is listed, because they are already in the footprint
And the list takes one footprint filter value, so no contradictory pair can be sent
```

> **Note — one value on both lists (tax-watched-inventory).** `GET /obligations` and
> `GET /instruments` take `footprint=in|all|watched` in place of the retired
> `outsideFootprint`, which now answers 422 as the watch feed's `inFootprint` does.
> `watched` asks `taxonomy_in_footprint`, unchanged, twice: the record is outside the scope,
> and inside it once the jurisdiction terms it reaches are set aside; a derived jurisdiction
> must be one the bank watches. Each obligation row carries its instrument's `jurisdiction`,
> which the screen's "Market we watch: Denmark" reads. `GET /library-updates` keeps its
> boolean `outsideFootprint` (D-84).

### FP-S14 — Markets stay inside the tenant and out of logs and error reports `@integration` (FP-04, NFR-01, AC-NFR1)
SEB edition reads: There is one organisation, so the steps about tenant B go. No request line, application log line or error report holds a jurisdiction key; logs go to Cloud Logging and there is no Sentry.
```gherkin
Given tenant A watches Norway and tenant B watches nothing
When tenant B reads its footprint
Then Norway is not watched and no id of tenant A's rows is returned
When tenant B asks to stop watching Norway
Then the answer is 404 and tenant A's row is unchanged
When tenant A watches and stops watching a market
Then the request line that the access log prints, the application log and the captured error-reporting transactions and error events hold no jurisdiction key
```

### FP-S15 — A change's jurisdiction comes from its authority, and the watch feed has the watched-market view `@integration` `@e2e` (FP-04)
```gherkin
Given a footprint whose only jurisdiction is Sweden
And changes from a Danish authority, from an EU authority and with no authority
Then the Danish change does not match, the EU change matches, and the change with no authority matches, because a missing jurisdiction never hides a record
Given the tenant watches Denmark and has the service "Custody"
When a user chooses "Markets we watch" in the watch feed
Then the Danish "Custody" change is listed with "Market we watch: Denmark"
And its case gets no urgency from the market and nobody is notified
```

### FP-S16 — A standard shows only to tenants whose regulatory scope names it `@integration` `@e2e` (FP-01, FP-02, INV-08, AC-FP3)
SEB edition reads: A standard shows only when the organisation's regulatory scope names it. An approver with footprint.approve approves the change with a fresh Entra ID step-up, and the audit event names the step-up event.
```gherkin
Given the dimension "Standards followed" of kind opt_in with the term "ISO/IEC 27001"
And the obligation "ISO/IEC 27001:2022 conformance" carrying that term under an instrument whose regime is "AI and ICT"
And tenant A's regulatory scope holds the regime "AI and ICT" and no standard
Then the obligation is absent from tenant A's inventory and appears with "Show all items"
And the regulatory scope page shows "None followed" for the group
When a compliance officer with footprint.request proposes adding "ISO/IEC 27001"
Then the preview reveals the obligation, hides nothing and shows no narrowing warning
When an approver with footprint.approve and a fresh step-up approves it
Then the obligation appears in the inventory
And one audit event records the added term with the assertion reference and the request
When the officer later proposes removing it
Then the preview counts the obligation as hidden and the warning shows
```

### FP-S17 — The pure rule and the SQL function agree on opt-in dimensions, whatever the flag says `@integration` (FP-01)
```gherkin
Given every combination of record terms and scope terms over a scope dimension and an opt-in dimension
Then in_footprint and taxonomy_in_footprint give the same answer for each
And a record carrying an opt-in term matches only when the scope names that term, also when the scope has no entry for the dimension
And an empty scope dimension still does not restrict
And a record carrying no opt-in term is unaffected by the opt-in dimension
When the opt-in dimension's restricts_footprint is false
Then both still treat it as restricting, and the regulatory scope read says it restricts
And calling in_footprint without restricting_dimensions()'s answer, which names the opt-in dimensions, raises a TypeError
```

### FP-S18 — A scope item the library does not cover is requested by one person and approved by another with a passkey `@integration` `@e2e` (OWN-01, FP-02, AC-OWN2)
SEB edition reads: A second person with footprint.approve approves with a fresh Entra ID step-up, and the audit event names the approver and the step-up event. No machine principal can ask for, approve or edit a scope item, and the step about tenant B goes.
```gherkin
Given a compliance officer in tenant A with footprint.request
When they propose a scope item with a name, the jurisdiction "Sweden", a regime term, an official reference and a public https source address
Then a regulatory scope change request is stored and shown as "Waiting for approval", and no term of the scope changes
When the same officer approves it
Then the request answers 409 with code "four_eyes_violation"
When a second person with footprint.approve approves it without a fresh step-up
Then the request answers 403 with code "step_up_required"
When they approve it with a fresh passkey assertion
Then the item is part of tenant A's regulatory scope, one audit event names the approver and the assertion, and the preview hid and revealed nothing
When any API key, a tenant's or the platform's, asks for, approves or edits a scope item
Then the request is refused and nothing is stored
And tenant B's fetch of the item answers 404
```

> **Note — how a scope item rides on the request (d89-scope-items-logic).**
> `POST /tenant/footprint/requests` takes `scopeItemAdds` (name, description, jurisdiction,
> regime term, official reference, public https address) and `scopeItemRemoves` (keys of
> items in scope) beside the terms, with the dry run, the one-waiting rule, four eyes and the
> passkey unchanged. The item is stored with the request as `requested`, with a key derived
> from its name that is never reused (`_2`, `_3` for a taken one); approval makes it
> `in_scope` or `removed` with a history row and one `scope_item.added` or
> `scope_item.removed` audit and outbox row carrying ids and keys only, and a rejection or
> withdrawal makes it `declined`. `GET /tenant/footprint` lists the items in scope with
> `research` (`waiting_for_agent` until the bank's own agent's research, d89-agent-research,
> reports more), and each request carries the items it adds and removes. Each list
> of the request is capped by `FOOTPRINT_CHANGE_MAX_TERMS` and the decision note at 2000
> characters (H24). Every route takes a person's session; `tests_scope_items.NoOtherWriter`
> fails when any module but the request logic writes a scope item. The `@e2e` half is
> d89-e2e-journey's: the officer asks on the regulatory scope screen, the request waits with
> Withdraw and never Approve for them, and the approver approves it with a passkey; the
> journey takes the item out again through the same door. OWN-01 is `built`.

### FP-S19 — J-12: the bank's own regulation, from scope item to "Private to us" `@e2e` (OWN-01, OWN-02, OWN-03, OWN-04, AC-OWN1, AC-OWN2, J-12)
SEB edition reads: The officer and the approver sign in with Entra ID, and each approval needs a fresh Entra ID step-up. The organisation's own agent files into the organisation's own queue, and the step about tenant B goes.
```gherkin
Given a compliance officer and an approver in tenant A, each signed in with a passkey
When the officer adds a regulation the library does not cover to the regulatory scope
And the approver approves the request with a passkey
Then the bank's own agent, run on the mock runner, files the bank's own instrument and obligations as proposals in tenant A's own queue
When the approver approves one of them with a passkey
Then the inventory lists the obligation labelled "Private to us"
And a member of tenant B who opens its address gets "not found"
```

> **Note — how J-12's research runs on the mock runner (d89-e2e-journey, 2026-09-27).** The
> mock runner files nothing by itself and no poller turns a runner's report into findings
> yet, so the journey plays the runner's report with `manage.py e2e_scope_findings`
> (E2E only, refused deployed): findings built from the run's own input
> (`scope_research.run_input`, D-98's fields) and filed through
> `runner_events.apply_finding`, the one door a bank's run files through. The bank's own
> instrument comes first; its duties follow once a person approved it, because a duty sits
> under an instrument the bank holds (d89-private-records). Tenant A's `scope-researcher` is
> seeded on (manual cadence, never due), and so is one researched regulation for PRO-S15
> and INV-S15 (`e2e_seed.EXPECTED_OWN_RECORDS`).

### I18N-S1 — Languages and jurisdictions are rows, never columns or branches `@integration` (I18N-01)
```gherkin
Given the seeded languages en, sv, da, nb, fi, et, lv, lt, de, nl and the jurisdictions EU, SE, DK, NO, FI, EE, LV, LT, DE, GB, NL, AT, CH with their authorities
And the International jurisdiction row for standards bodies, of kind international
Then no model column and no code branch names a language or a country
And instrument.jurisdiction and authority.jurisdiction reference the jurisdiction table
And a user's locale references the language table
```

### I18N-S2 — Translations are rows with the original marked and machine output labelled `@integration` (I18N-01)
```gherkin
Given an obligation summary written in sv
When a machine translation to en is stored
Then a translation row exists per language with the original marked
And the en row carries machine_translated true and a review state
And the API returns the requested language, falling back along the user's language order
```

### ACC-S2 — An entry's scope narrows the footprint and can never widen it `@integration` (ACC-02, AC-ACC1)
```gherkin
Given a tenant footprint covering trading, cards and payments
And an entry naming the Trading department, whose products carry the derivatives and securities product types
When the effective scope is computed
Then it holds the trading terms and no card term
And an obligation carrying no product type at all is in scope, because an empty dimension does not restrict
And an obligation carrying only the card product type is not
When the entry names a product whose term is outside the tenant footprint
Then that term is not in the effective scope: the intersection is taken from the footprint table
When the entry names no department and no product
Then its effective scope is the tenant footprint exactly, through the same code path
```

### FP-S20 — The regulatory scope suggested from the register facts, approved by a second person `@integration` `@e2e` (FP-05, FP-02, AC-FP4, J-13)
SEB edition reads: There is one waiting request for the organisation. An approver who holds footprint.approve approves it with a fresh Entra ID step-up.
```gherkin
Given Example Bank AB, Example Fonder AB and Example Liv Försäkring AB carry register facts and the scope names no legal-entity type, regime, service type or market
When an officer holding footprint.request reads the suggestions
Then they add the legal-entity types the companies hold and the markets of the companies' countries and branches, each line naming the company and the register line behind it
And a dimension in which the companies hold every licence-bound term is left open, while one they hold only part of gains the held terms with the cross-cutting ones
And they exclude banking, insurance and payments from Example Fonder AB's own scope, and suggest nothing for a company without register facts
When the officer files them as one request
Then it waits like any change: one waiting request per bank, the preview counted, the company lines listed
And the officer cannot approve it, and an approver holding footprint.approve approves it with a passkey
Then the group terms and the company exclusions are written with one history row and one audit event each, and the suggestions are empty
When a re-read finds a new licence for Example Fonder AB
Then the suggestions put the term it gives back into Example Fonder AB's scope, and nothing changes until a request is approved
```

### FP-S21 — A company's exclusions are checked and kept apart from the bank's view `@integration` (FP-05, FP-01)
```gherkin
Given an officer files a request with a company line
When the line names a unit that is not an active legal entity, or a term in a dimension that is not licence-bound
Then it answers 422 "not_a_legal_entity" or "dimension_not_narrowable" and nothing is stored
When an approved request excludes insurance from Example Fonder AB
Then the bank's regulatory scope, its inventory and its preview counts are unchanged
And a later request lifting it puts the term back in the company's scope, with its history row
```
