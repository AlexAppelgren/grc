# register — The obligations register

> **App spec.** Source: `PRD.md` Module REG (REG-01–REG-08, AC-REG1, AC-REG2, J-10), playbook 4.3
> ("applies" and "we comply" are separate facts), 6.7 (obligation and gap pills),
> `docs/inputs/INPUT_DELTAS.md` §4 (`version` and `If-Match`).
> The PRD is the source of truth; on any conflict the PRD wins. Update this
> file whenever the PRD version bumps or a feature lands.

## 1. Business / user context

The register is the tenant's judgement laid over the shared library. Per
obligation the bank records whether it applies and why, who owns it, its
compliance status per legal entity, a status note, risk, the process and
system, where evidence lives, the next review, gaps with remediation, and the
internal items (policy, procedure, control, process, system) it links to.

"Applies" and "we comply" are separate facts, so a gap can never hide behind
an applicability flag. Applicability is set by one compliance person, confirmed
in a dialog and audited, with no second approver and no step-up (D-75). Risk
acceptance is behind four eyes.

A legal entity follows a standard when its applicability on that standard's one
conformance obligation is set to "Applies"; that answer is the only record of it. For
each following entity the tenant lists the clauses and controls it works with as
units, by its own reference and in its own words, one by one or pasted with a
dry run. Each unit has its own applicability, reason, status and gaps, and its
reference and words are fixed once it has history. The register filtered by
standard and entity is the Statement of Applicability. A unit may exist only
under a standard the library admitted, for an entity whose conformance row
applies, which keeps the product out of general-purpose GRC by structure.

Deliberately simplified: the whole register is R2 (chunk 8). Yearly
attestation and waivers are R3. Copying units forward to a new edition or
another entity, and evidence per unit, are deferred (D-41).

PRD 0.5 (D-76, ADR 0057) lets the bank's own agents read this register. With the
tenant reach switch on (ACC-08, `apps/governance`) and the per-entry toggle set,
an agent access credential holding `tenant:read` reads the register decisions on
the obligations in its scope: applicability and its reason per legal entity,
compliance status and status note, how we read this rule, owner, process, system,
next review and the linked internal items. Never gaps, never cases or their
assessments, never comments, never evidence of any kind, never the audit log, and
never a private record, which D-57 keeps away from every model. A `tenant:read`
is a read of settled decisions: a gap or an open case is the bank arguing with
itself, and it is not what an agent building a service needs in order to build it
right.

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
works. Here that means the register decides the bank's own obligations as it decides
shared ones (OWN-04): applicability by one person holding `applicability.approve`
(D-75), compliance status per entity as a separate fact. OWN-05 lets the bank's own
agent propose an obligation's controls as linked internal items of the control kind
(REG-05), approved in the bank's own queue; what a control inventory holds waits for
Alex's answer (D-91), so REG-S17's control half is written to the default.

## 2. Requirements

Priority: MoSCoW (PRD §6). Status: `pending` | `in_progress` | `built` | `verified`.

| ID | Requirement (condensed; full text in PRD) | Priority | Release | Status | SEB edition |
|----|----|----|----|----|----|
| REG-01 | Applicability per obligation, per legal entity where it spans several, and per unit of a standard, with a reason, set by one person holding `applicability.approve` after a confirmation dialog, with an audit event and no second approver or step-up (D-75); many answers are set either in one confirmed call of at most `REGISTER_BULK_MAX` rows or by a Decide all run without a limit (D-128), each row with its own audit event | M | R2 | built | kept |
| REG-02 | Compliance status, status note, risk, owners, process, system, evidence location, next review, per legal entity where the obligation spans several | M | R2 | built | kept |
| REG-03 | Gaps with owner, severity, target date, remediation, and risk acceptance behind four eyes | M | R2 | built | kept |
| REG-04 | Assessment history and "how we read this rule" per obligation | S | R2 | built | kept |
| REG-05 | Linked internal items (policy, procedure, control, process, system) with external references | M | R2 | built | kept |
| REG-06 | Yearly attestation by the owner, and waivers | C | R3 | pending | kept |
| REG-07 | Recurring duties on the roadmap from recurrence rules | S | R2 | built | kept |
| REG-08 | Statement of Applicability: units per following legal entity, by reference and in the tenant's own words, entered one by one or pasted with a dry run, each with applicability, a reason, a status and gaps, fixed once it has history; nothing written under a standard is indexed, sent to a model or shown to another tenant | M | R2 | built | kept |
| ACC-04 | An agent access credential holding `tenant:read`, under an entry with tenant reach on, reads the register decisions on the obligations in its scope. Never gaps, cases, comments, evidence, the audit log or a private record | M | R2 | built | kept |
| OWN-05 | The bank's own agent may propose a private obligation's controls as linked internal items of the control kind (REG-05), approved in the bank's own queue (D-99) | S | R2 | built | kept |

REG-01's reason may be drafted by AI on the person's request (D-143, ADR 0069, Alex
2026-11-13: "licence facts only"): `POST /applicability/reason-draft` sends a model the chosen
answer, the company's licence facts and the library's shared facts, and nothing typed, named or
otherwise the bank's own; REG-S23.

REG-07 is `in_progress` (c8-recurring-duty-proposal, 2026-09-25): the library half is built. A
recurring duty is a shared library row (library 0010) whose only door is the
`new_recurring_duty` proposal, sourced field by field at creation and over a reviewer's
correction, applied with its audit row and the obligation's re-index in one transaction, and
stamped with both agents when an agent confirms it. Its RRULE goes through
`apps/library/recurrence.py`, which refuses a rule it cannot parse, one finer than a day, one
that never falls due, and one over `RECURRENCE_MAX_OCCURRENCES` in ten years (422
`invalid_recurrence`). The tenant occurrences and REG-S10 are `c8-reg-duty-occurrences`'.

## 3. Acceptance criteria (from PRD, condensed)

The PRD states no lettered criterion for this module. The criteria below are
the PRD rows and the playbook rules read as tests:

- **AC-REG1** An officer holding `applicability.approve` sets 93 unit decisions
  for one entity in one call, after confirming all of them in one dialog.
  Nothing is stored before they confirm, no step-up is asked, and 93 audit
  events name the officer, each unit's value before and after, and its reason.
  `REGISTER_BULK_MAX` caps a call, and a call above it stores nothing. Many
  answers are set either in such a call or by a Decide all run without a limit:
  one confirmed act with one answer and one reason over everything the register
  offers for one company that nobody has answered, a regulation of it or the
  ticked rows, carried out by the worker a chunk of `REGISTER_BULK_MAX` at a
  time, each row through the same logic and with its own audit event (D-128).
- **AC-REG2** Nothing a tenant writes under a standard (units, notes, gaps,
  assessments, interpretations, links) appears in a search chunk, an embedding
  input or an AI-generation input, and tenant B receives 404 for it.
- Setting applicability stores the value and reason at once, after the person
  confirms it in a dialog, and writes one audit event naming them, the value
  before and after, and the reason. No request, no second approver, no step-up
  (D-75).
- The obligation row shows applicability ("Applies" or "Does not apply") and,
  only if it applies, the compliance status pill whose tone comes from the
  category (compliant `positive`, partly `warning`, gap `negative`, not assessed
  `information`).
- A gap may name a live Statement of Applicability unit under its own register entry, and is
  then in the unit's legal entity; any other unit answers 422 `unknown_unit` (D-41).
- A gap shows status, severity and source as pills; risk acceptance needs
  `risk.accept.approve` by a second person with step-up and a reason key.
- Tenant-editable rows carry `version`; a write without a matching `If-Match`
  answers 409 `stale_write`.

## 4. Test scenarios (Gherkin)

Integration scenarios live in `tests_scenarios.py`; E2E scenarios in
`frontend/tests/e2e/register.journey.spec.ts`. Each test carries its scenario ID.
Stubs stay skipped until the feature lands; never delete a scenario without
updating this file.

### REG-S1 — One compliance person sets applicability after confirming it `@integration` `@e2e` (REG-01)
```gherkin
Given a compliance officer with applicability.approve
And an obligation that spans several legal entities, where the answer names its entity's scope row
When they open "Does it apply to <company>?" and choose "Does not apply" with a reason
Then nothing is stored before they press "Set to Does not apply", and nothing asks them again after it
When they press it
Then the obligation shows "Does not apply" with the reason at once, with no "Waiting for approval" and no step-up
And one audit event records the person, the value before and after, and the reason
When they cancel the dialog instead
Then nothing is stored and no audit event is written
```
`@integration` proves the confirmed call: stored at once, no step-up, one audit event. The
dialog, its one button and its cancel are the screen's, proved by the `@e2e` journey.

### REG-S2 — Only a holder of applicability.approve sets applicability `@integration` (REG-01)
```gherkin
Given a member without applicability.approve
When they set applicability on an obligation
Then the request answers 403 with requiredPermission "applicability.approve" and nothing is stored
```

### REG-S3 — Compliance status and its details are kept per legal entity `@integration` `@e2e` (REG-02)
```gherkin
Given an obligation that applies to "Bank AB" and "Bank Finance AB"
When the owner records "Compliant" for Bank AB and "Partly compliant" with a status note for Bank Finance AB
Then each entity row holds its own status, note, risk, owner, process, system, evidence location, next review, and its own applicability with its reason and decision time
And the obligation row shows the worse of the two as its pill
```

### REG-S4 — "Applies" and "we comply" are separate facts `@integration` (REG-01, REG-02)
```gherkin
Given an obligation marked "Does not apply"
Then its compliance status is untouched and still readable in history
When applicability is later set back to "Applies"
Then the previous compliance status and its gaps are visible again, nothing was deleted
```

### REG-S5 — A gap has an owner, severity, target date and remediation `@integration` `@e2e` (REG-03)
```gherkin
Given an obligation with status "Gap"
When the owner chooses "Record a gap" with severity high, a target date and a remediation plan
Then the gap shows the pills "Open" as negative, "High" as negative and its source
And the roadmap lists the target date as "Our deadline"
When remediation starts
Then the gap status reads "Remediating" as warning
```
`@integration` covers every step, the roadmap line included since `c8-home-standing-roadmap`
built the gap target branch; the journey reads the gap's target under the roadmap's "Our
deadlines" and opens its obligation from there (`c8-ui-home-register`). A gap is owned by a person or a team; a gap on an obligation, or a legal entity, whose
answer is "does not apply" is refused with 409 `does_not_apply`, and a gap on a Statement of
Applicability unit is `c8-units-paste-soa`'s (c8-reg-gaps-risk).

### REG-S6 — Risk acceptance is behind four eyes with step-up `@integration` `@e2e` (REG-03)
SEB edition reads: A different holder of risk.accept.approve approves with a fresh Entra ID step-up, and the audit event records both people and the step-up event.
```gherkin
Given an open gap
When a compliance officer chooses "Accept the risk" with a reason key
Then the gap shows "Waiting for approval" and its status does not move
When the same officer tries to approve it
Then the request answers 409 with code "four_eyes_violation" and nothing is written
When a different holder of risk.accept.approve with a fresh step-up approves
Then the gap reads "Risk accepted" as information and the audit event records both people and the step-up assertion
```
Amended by c8-reg-gaps-risk: four eyes compare the approver with the person who asked for the
acceptance, as `gap_four_eyes` does (INPUT_DELTAS, c8-register-models), so the requester is a
compliance officer, who holds `risk.accept.approve` too, rather than the owner, who cannot
approve at all. Reopening a closed or accepted gap clears the acceptance, audited; the
acceptance stays in the audit log.

### REG-S7 — Assessment history and "How we read this rule" are kept per obligation `@integration` `@e2e` (REG-04)
```gherkin
Given an obligation assessed twice over a year
When a user opens the obligation
Then "How we read this rule" shows the current interpretation with its author and date
And the history lists each earlier assessment unchanged, with who and when
```

An interpretation is a version without an approval step (plan 7.2): every save writes the
next version under `If-Match` and stamps the one before superseded, which stays readable;
no second person and no four-eyes check apply. Its text never reaches an audit value, a log
or the outbox; the audit row names the obligation and the version number.

### REG-S8 — Linked internal items carry external references `@integration` `@e2e` (REG-05)
```gherkin
Given an obligation
When the owner links the policy "Client asset policy" with the reference "POL-014" and the control "Daily reconciliation" with a link kind from the tenant vocabulary
Then "How we handle it" lists both as linked internal items with their kind label and external reference
And the API exposes them so an external GRC system can read the links
```

There is no separate internal-items screen in R2: a link either picks one of the bank's
internal items or creates it from the same call, with its kind (a `link_kind` row), name,
reference, url, owner person or team, org unit, external system and reference and review
dates, one audit event each. The dialog finds an item to pick through `GET /internal-items`, the bank's
active items by name or reference under `register.read`. Every link points at an item, which carries the kind; the link
dates, one audit event each. Every link points at an item, which carries the kind; the link
keeps its own label, url and external reference. Removing a link stamps `removed_at` and
`removed_by`; the link row and the item stay, and the list shows live links only.

### REG-S9 — Yearly attestation and waivers `@integration` `@e2e` (REG-06)
```gherkin
Given an obligation whose owner last attested 13 months ago
Then the owner sees it as due for attestation and the roadmap shows the date
When the owner attests it
Then an attestation row records the person, date and the status attested to
When a waiver is granted for a gap with an expiry
Then the gap shows the waiver and its expiry and returns to open when it lapses
```

### REG-S10 — Recurring duties appear on the roadmap from recurrence rules `@integration` (REG-07)
```gherkin
Given an obligation with a duty recurring every quarter, next due 2026-12-31
When the roadmap for Q4 2026 is read
Then the duty appears with "Our deadline"
When it is completed
Then the next occurrence 2027-03-31 is generated in the tenant's timezone
```
`@integration` is green (c8-duty-occurrences, x-roadmap-case-deadlines): the occurrence due
2026-12-31 reads back through `listDuties` and on the roadmap for Q4 2026 as an internal item
("Our deadline") with its owner, and completing it generates exactly 2027-03-31 in the
tenant's timezone, which takes its place on the roadmap. The first occurrence is written when
applicability becomes "applies", never on a read.
`@integration` is green up to its roadmap line (c8-duty-occurrences): the occurrence due
2026-12-31 reads back through `listDuties`, and completing it generates exactly 2027-03-31 in
the tenant's timezone. The roadmap line ("the duty appears with 'Our deadline'") is the
roadmap's duty branch, which `c8-home-register-feeds` builds and asserts in this test. The
first occurrence is written when applicability becomes "applies", never on a read.

### REG-S11 — A stale write on a register row is refused `@integration` (REG-02)
```gherkin
Given two owners loaded the same tenant obligation at version 3
When the first saves with If-Match 3
Then the save succeeds and the version becomes 4
When the second saves with If-Match 3
Then the request answers 409 with code "stale_write" and nothing is merged
```

### REG-S12 — A legal entity follows a standard when its applicability is set to "Applies" `@integration` `@e2e` (REG-01, REG-02)
SEB edition reads: The organisation follows the standard and the entities are its own legal entities. The rest is unchanged.
```gherkin
Given tenant A follows a standard and has the entities "Example Bank AB", "Example Fonder AB" and "Example Liv Försäkring AB"
Then the conformance obligation offers every legal entity, and reading it writes no scope row
When an officer with applicability.approve sets "Applies" for Bank AB with the reason "Certified" and "Does not apply" for Liv with a reason, confirming each
Then each answer carries its entity's scope row, created in the same transaction, and no other row changes
And Bank AB's row reads "Applies" with its reason and decision time, and Liv's reads "Does not apply"
And the obligation row shows the worse of its entity statuses as its pill
```
`@integration` proves the span, the confirmed answers and their scope rows, with every entity
status left as it was; the worse-of pill is the register read's (`c8-reg-status`).

### REG-S13 — A tenant lists its clauses and controls as units in its own words `@integration` `@e2e` (REG-08)
```gherkin
Given Bank AB's conformance row for a standard applies, and an officer with register.edit
When they paste 12 lines for Bank AB, each an invented reference and their own title
Then a dry run lists the rows it will create and refuses duplicate references and over-long lines
When they commit
Then 12 units exist for Bank AB, each with one audit event
And the form offers no field for the standard's text and asks for their own words
When they add a unit for Liv, whose conformance row does not apply
Then the API answers 422 with code "scope_not_applicable"
When they add a unit under an obligation whose instrument is not a standard
Then the API answers 422 with code "units_only_under_standards"
When they rename a unit that has an applicability decision
Then the API answers 409 with code "unit_has_history" and the unit is unchanged
And a unit with no history can be renamed with If-Match or removed, each audited
```

### REG-S14 — Unit decisions are set from the paste in one confirmed call `@integration` `@e2e` (REG-01, REG-08, AC-REG1)
```gherkin
Given an officer with register.edit and applicability.approve pastes 93 invented units for Bank AB, each with "applies" or "does not apply" and a reason
Then a dialog shows the 93 decisions and asks them to confirm before anything is stored
When they confirm
Then each unit carries its own decision, reason and time, and 93 audit events name the officer
And a call with more rows than the configured cap is refused and stores nothing
```
`@integration` proves the paste's commit: its units and the decisions its lines carry are
stored in one transaction, the decisions through the same bulk path as `POST /applicability`,
all of it or none, and a line with a decision needs `applicability.approve`. The dialog is the
screen's step.

### REG-S15 — The register filtered by standard and entity is the Statement of Applicability `@integration` `@e2e` (REG-08)
```gherkin
Given Bank AB's decided units under a standard
When the officer filters the register by that standard and by Bank AB
Then each unit shows its reference, the tenant's title, applies or does not apply, the reason, the status pill, the person who set it and the decision date
And each unit's history lists its applicability decisions with who and when
And the conformance row shows its own assessed status, and no status is computed from the units
And Today's standing counts the standard as one obligation
```
`@integration` proves the statement (`getStatementOfApplicability`): each unit's history is its
own decision events, a standard outside the regulatory scope is hidden (404) and nothing is
deleted, and an entity that does not follow the standard has none (422
`scope_not_applicable`). Today's standing on `GET /home` counts the standard once, in its
conformance entry's own category, however many units sit under it.

### REG-S16 — J-10: a legal entity follows a standard from regulatory scope to Statement of Applicability `@e2e` (FP-02, TEN-02, REG-01, REG-08, J-10)
SEB edition reads: The approver approves the regulatory scope item with a fresh Entra ID step-up. The rest of the journey is unchanged.
```gherkin
Given the seeded compliance officer and approver of tenant A
When the officer adds the standard to the regulatory scope and the approver approves it with a passkey step-up
And the officer records the certificate on Example Bank AB with its next audit date
And sets "Applies" for Bank AB with the reason "Certified", confirming it in a dialog
And the officer pastes three invented units with applicability and reasons
And confirms all three in one call
Then the register filtered by that standard and Example Bank AB shows the three decisions
And the roadmap shows the next audit as "Our deadline"
```

### REG-S17 — The register decides the bank's own obligations as it decides shared ones, and links their controls `@integration` (OWN-04, OWN-05, REG-01, REG-02, REG-05)
SEB edition reads: The organisation's own agent proposed the obligation and a second person in the organisation approved it. An approver with private_records.approve approves each control with a fresh Entra ID step-up, and the step about tenant B goes.
```gherkin
Given an obligation tenant A's own agent proposed and a second person in tenant A approved
When an officer with applicability.approve sets "Applies" for a legal entity with a reason, after confirming it
Then it is stored and audited as for a shared obligation, with no second approver and no step-up
And its compliance status is set per legal entity as a separate fact
When the bank's own agent files the obligation's controls as proposals of linked internal items of the control kind
Then each waits in tenant A's own queue, and an approver with private_records.approve approves it with a passkey
And the control is a linked internal item on the obligation's register entry
And nothing written on it reaches the search index or a model, and tenant B's fetch answers 404
```

> **Note — the control half is built to D-99 (d89-controls, 2026-09-27).** A control is a
> REG-05 internal item of the `control` link kind with the fields REG-05 gives it (name and
> reference), linked to the bank's own obligation by the approval of a `new_control`
> proposal (apps/proposals/private_controls.py); `test_reg_s17` proves it end to end and
> apps/proposals/tests_private_controls.py the refusals.

### ACC-S4 — With tenant reach on, an entry reads the register decisions in its scope and nothing else `@integration` (ACC-04)
```gherkin
Given an entry with tenant reach on, holding tenant:read, whose scope covers four obligations the bank has decided on
When it reads the register
Then each row carries applicability and its reason per legal entity, compliance status, the status note, how we read this rule, the owner, the process, the system, the next review and the linked internal items
And no gap, case, assessment, comment, evidence row or audit row appears in any response
And a private record of the bank appears in none of them
When it reads a register entry for an obligation outside its scope
Then the request answers 404
```

> **Note — acc-register-read.** Built as `listRegisterEntries` (`GET /register-entries`) and
> `readRegisterEntry` (`GET /register-entries/{obligationId}`), key-only, in
> `apps/register/agent_read.py`; `tests_agent_read.py` holds the rule branches. Beside the
> private record, an obligation under a standard is left out too (REG-08, AC-REG2), and an
> obligation in scope nobody decided on reads as `under_assessment` (D-110, acc-register-read).

### REG-S18 — A rule outside a company's licences is not offered for that company `@integration` (FP-05, REG-01)
```gherkin
Given Example Fonder AB's own scope excludes banking, insurance and payments after an approved request
When the register lists the entities an obligation spans
Then an obligation tagged only payments spans Example Bank AB and not Example Fonder AB
And an obligation tagged payments and securities spans both
And an AML obligation spans every entity, and an entity with no exclusions is spanned as before
```

### REG-S19 — What applies lists, per company, the obligations its licences leave in span, with the answer so far `@integration` (REG-01, FP-05)
```gherkin
Given Example Bank AB, Example Fonder AB and Example Liv Försäkring AB, and payments is outside Example Fonder AB's own scope after an approved request
And an officer answered "Applies" for Example Bank AB on a duty that spans the bank and the fund company, and "Does not apply" for a duty on banks alone
When a member reads "What applies"
Then each company is listed with how many obligations the register offers for it, and how many apply, do not apply and are under assessment
And the payments regulation is listed for Example Bank AB and not for Example Fonder AB
And the answered duty reads "Applies" with its reason for Example Bank AB and "Under assessment" for Example Fonder AB, each row naming its company as the target of an answer
And the duty on banks alone reads "Does not apply" with the obligation as a whole as its target, and is not offered for Example Fonder AB
And the regulation's roll-up counts what the inventory lists under each answer, and its statuses add up to what applies
And no row carries a suggested answer, and reading stores nothing and writes no audit event
```
`@integration` proves the four reads of `apps/register/company_view.py`: `listApplicabilityCompanies`,
`listApplicabilityRegulations`, `listApplicabilityRows` and `getInstrumentApplicability`, each a
person's session holding `register.read`. An obligation is offered for a company when the
inventory lists it and it spans the company; the target of an answer is the company where the
obligation spans two or more legal entities and the obligation as a whole where it spans fewer,
as the obligation page asks; a row nobody answered reads as under assessment at version 0.
`tests_company_view.py` holds the agreement with the obligation page row by row, the span as
SQL against `_spans`, the filters, the refusals and the pinned query counts.

### REG-S20 — A whole company's unanswered obligations are decided in one confirmed run `@integration` (REG-01, AC-REG1b)
```gherkin
Given Example Bank AB, for which the register offers four obligations: one an officer answered "Does not apply", three nobody has answered
And "What applies" reads three to decide for the company
When an officer holding applicability.approve chooses "Decide all", answers "Applies" with one reason and confirms
Then the call answers at once with a run of three, before anything is set, and one audit event records the decision without the reason
When a colleague answers one of the three "Does not apply" before the worker reaches it
And the worker carries out the run
Then the two others read "Applies" with the reason, each with its own audit event naming the officer and the reason
And the colleague's answer survives, counted by the run as skipped, and the obligation answered before the run is as it was
And the obligation page shows the run's answer, and "What applies" reads none left to decide
When a later run's worker fails part way
Then that run reads finished and failed, and one audit event records that it stopped, with what it had set and without the reason
```
`@integration` proves `decideAllApplicability` and `readDecideAllApplicability`
(`apps/register/decide_all.py`, `tasks.decide_listed`), each a person's session holding
`applicability.approve`, with no step-up and no second approver (D-75). The run is D-128's shape
for applicability, after the owner's "Dont limit at 100 approvals.... same issue as with
approving library etc, make an approve all kinda solution" (Alex, 2026-11-12): the call reads the
targets of that moment, writes one audit row and answers 202; the worker puts each target through
`applicability._store`, the door of a single answer, a chunk of `REGISTER_BULK_MAX` in a
transaction of its own, and the screen reads the progress from the cache
(`REGISTER_DECIDE_ALL_KEEP_S`).

- **Targets.** The obligations offered for the company (REG-S19's definition) that nobody has
  answered: the row an answer lands on does not exist, or names no person who set it. A row a
  person answered is never a target, whatever the answer, one a colleague deliberately left
  under assessment with a reason included; one answered between the call and the worker's turn
  is skipped. A selection may name at most `REGISTER_DECIDE_ALL_SELECTED_MAX` rows, which bounds
  a request body and not the run; a selected row the register does not offer for the company is
  404 and nothing starts.
- **The reads say the same.** Every counts object of REG-S19's reads carries `toDecide`, the
  number a run under the same company and regulation would decide, and the two paged lists
  filter by `state` (`to_decide` or `decided`) instead of by answer; `decidedBy` is null exactly
  on a row to decide.
- **Who.** Every row's audit event names the person who started the run; nothing is written as
  the system. Before each chunk the worker reads afresh that the person is an active member
  holding `applicability.approve` and that the company is still an active legal entity, and
  otherwise stops once with `register.decide_all_stopped`. A chunk creates the rows its targets
  name before it reads who answered them, so a colleague's first answer written at the same
  moment is read under the row's lock and never overwritten.
- **The reason.** Stored on every row and in that row's audit event, as a single answer stores
  it. It rides in no task argument and no log line: the worker reads it from the cache beside
  the run's state, where it is dropped when the run ends.
- **One run at a time.** A second start by the same person in the same bank is 409
  `decision_running` unless the running one has said nothing for `REGISTER_DECIDE_ALL_STALE_S`.
  The start and each chunk read and keep the run's state under one lock of the bank and the
  person, so two starts at once are one start and one 409. A task acts only on its own run and
  its own place in it, so a chunk delivered twice, even at once, decides nothing the second
  time, and a replaced run decides nothing and records that it stopped. A chunk whose task
  fails, at its commit too, ends its run as finished and failed, and the task's failure hook
  writes one `register.decide_all_stopped` row with `stopped` "failed" and what its committed chunks counted, in
  a transaction of its own once the failed one has rolled back, never the reason (D-140).

`tests_decide_all.py` holds the rule branches: the filters, the refusals, a grant taken away
part way, a row the door refuses, the chunks, the reason kept out of arguments and logs, and
the query counts of the start and of one chunk.

### REG-S22 — A compliance officer decides what a company's licences bring in, in one go `@e2e` (REG-01, FP-05, AC-REG1b)
```gherkin
Given Example Liv Försäkring AB, for which the register offers the ISK control statements under SFL and nobody has answered them for the company
When a compliance officer opens "What applies" from the menu and picks Example Liv Försäkring AB
Then the company shows how many obligations it has to decide, and SFL is listed with why it is listed and how many of its obligations are to decide
When the officer opens SFL and chooses "Decide" on it
Then one dialog asks "Does it apply to Example Liv Försäkring AB?", names how many obligations in SFL it covers, and has "Applies" chosen
And the reason holds a sentence suggested from the licence facts, labelled as suggested until the officer changes it
When the officer confirms "Set" to Applies
Then the run's progress shows until it has finished, saying how many it set
And each of those obligations reads "Applies" in the officer's name, and nothing is left to tick on them
And the obligation page shows the reason the run stored
```
`@e2e` proves the screen over REG-S19's reads and REG-S20's run (`frontend/src/components/applies/`,
`frontend/tests/e2e/register.journey.spec.ts`): the address carries the company, the open
regulation and the filter; a regulation's rows are read only while it is open; the same dialog
serves everything to decide, one regulation and the ticked rows, and starts one run with no
limit; a member without `applicability.approve` reads the page with no box and no Decide button.
The suggested reason is built in the browser from `through` and the company's register facts,
with no model call, and states only facts the bank holds, never the answer
(`frontend/src/features/applies/suggestion.ts`). An answered row never reads as to decide
again, so the journey's teardown answers each row "Not assessed", as REG-S1 leaves its row.

### REG-S23 — AI drafts the reason from the licence facts alone, and the person stands behind it `@integration` `@e2e` (REG-01, D-143)
```gherkin
Given Example Bank AB with Finansinspektionen's register facts and a licence the bank recorded with a reference and notes of its own
And an officer holding applicability.approve opens "Does it apply to Example Bank AB?" on an obligation of the Securities Market Act
When they choose "Draft with AI"
Then the reason field holds a draft labelled "AI draft — check it before you set it"
And the model was given the answer, the register lines with the scope terms they bring, the recorded licence's type and grant date, and the regulation's and the obligation's library facts
And it was given no company or bank name, no person's name, nothing anyone typed and none of the licence's own reference or notes
And the AI log holds one row naming the officer, as a draft
When they set the answer with the draft as it stood
Then the AI log row reads confirmed in their name, and the decision's audit event names the draft
When the bank has switched its AI features off
Then asking for a draft answers 403 feature_off and no model is asked
When the obligation is the bank's own record or sits under a standard
Then asking for a draft answers 422 draft_refused and no model is asked
```
`@integration` proves the call and the confirmation (`draftApplicabilityReason`,
`apps/register/reason_draft.py`); `tests_reason_draft.py` holds the rule branches: the prompt the
mock model received, the refusals, the caps, a failed model, a colleague's draft and Decide all.
The dialog's button, label and errors are the screen's, proved by vitest. The `@e2e` journey
(`frontend/tests/e2e/register.journey.spec.ts`, on the SEB edition's stack) asks for the draft on a
duty the bank and the insurer both hold, sets the answer with the stand-in model's draft as it
stood, and reads the AI log row confirmed in the officer's name; the refusals no screen control
sends stay with the integration tests.
