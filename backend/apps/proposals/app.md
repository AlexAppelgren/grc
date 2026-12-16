# proposals — The review queue

> **App spec.** Source: `PRD.md` Module PRO (PRO-01–PRO-04, AC-PRO1–AC-PRO2), playbook
> 4.3 and 14, D-14, `docs/inputs/INPUT_DELTAS.md` §5.
> The PRD is the source of truth; on any conflict the PRD wins. Update this
> file whenever the PRD version bumps or a feature lands.

## 1. Business / user context

The library is shared by every bank, so no single agent or person edits it.
Agents and people propose; a second, independent principal reviews from the
queue, may correct scope and wording, and approves. Approval applies the
payload, writes the new version, the audit row and the search re-index in one
transaction. The proposer never approves their own proposal, and the database
enforces it.

Since PRD 0.4 (Alex, 2026-09-20, D-62 and ADR 0054) that second principal is
usually an agent: bleqq staffs no editorial function, so a platform API key
bound to an agent definition, holding the scope `proposals:review`, reads the
same queue a person reads and approves, corrects or rejects through the same
logic. Independence is what four eyes means here — a different agent definition
and a different key from the proposer — and the check constraint refuses a row
whose user, key or agent matches on both sides. A person approving still steps
up with a passkey; a key cannot step up, so for an agent the gate is the scope,
the constraint and the model call behind its decision: an agent's approval or
rejection names the model, the output and its citations and an open run of its
own key, and is refused without them; the call is logged in the AI output log
with the decision, and the audit row names the run (D-80). A person sends
neither. A record applied from a proposal an agent
confirmed carries machine-confirmed provenance (INV-05), never a person's
verification. An obligation version carries it, and since taxonomy 0007 so do a
library list row and a taxonomy term: the approval that writes their wording
records `user` or `agent`, the confirming agent and the proposal. Every label an
agent's approval writes is stored machine-made, and the row keeps naming the
agents until a person has approved all the wording they left. A new instrument
records it on its row, and a new obligation on its row and its first version. So
an agent approves every kind whose record can name it: an obligation version, a
new instrument, a new obligation and, since Alex lifted D-79's interim refusal on
2026-09-23, every vocabulary and term kind. A provision and its versions have no
such column, so `new_provision` and `new_provision_version` answer an agent 409
`person_review_required` and wait for a person, as will any kind added later
without that provenance (D-79). A key bound to no agent definition is
refused at the queue's gate with 403 `agent_not_bound`.

The prototype shows the tenant's compliance officer approving agent
proposals. That is the one place the prototype is wrong: the queue lives in
the console with the `library_editor` role, which bleqq keeps and staffs with
nobody — it is how the platform watches what the agents decided, takes a
proposal over, and switches a human approver back on without rework. Tenants
see library updates and can report a problem, and that report stays inside the bank that filed it: no
editor, other bank, agent or model reads it, and the library is corrected
instead by the watch agents' re-check, which proposes the correction like any
other (D-50, ADR 0043).

A bank reads none of that queue. It reads the other end of it: `GET /library-updates`
lists what was approved and applied since it last marked the library as seen, titled by
the library record and never by the request that carried it, cut to its own footprint,
naming no person, and naming by definition key the agents that proposed or confirmed a
change (INV-05, D-62). Its own requests to a shared list it follows through
`GET /tenant/proposals`, which answers its rows and no other bank's.

The library's starting inventory arrives through this queue too (D-118, ADR 0065). The
baseline in `apps/library/baseline/` is researched data in the shape a proposal takes, and
`manage.py file_library_baseline` files what the library neither holds nor has open as
proposals of the platform agent `library-baseline`, instruments first, each duty once
its instrument is approved, and each provision once the duties it names are
(`apps/proposals/baseline.py`). A second principal approves each one as any other: a person
with a passkey today, the confirming agent once it runs, and a provision or a summary always
a person.

The library's translations arrive the same way (D-129, Alex 2026-11-09: "We should probably
also translate the summary to all languages that the platform supports, while having the
original language text available as well"). `new_translations` adds machine translations of
one shared instrument's or obligation's title and summary in the content languages it lacks,
an obligation's summary being its version in force: rows are only added, each labelled
machine-made and never the original, whoever approves, and a language the record already
holds is 409 `duplicate_key` when filed and at apply. The platform agent `library-translator`
files them (`apps/proposals/translations.py`): one logged model call per record (purpose
`translation`) under a keyless run of its own, the answer read strictly as untrusted text and
screened like any proposal, a record skipped while one of its translation proposals is open
and never asked again in the same words. The beat queues at most
`LIBRARY_TRANSLATION_RUN_MAX` records per `LIBRARY_TRANSLATION_MINUTES`, one task each, and an
approval adding an obligation or an instrument's summary queues the same fan-out once per
approval window; 0 minutes
switches both off. A translation row names no confirming agent, so an agent's approval is 409
`person_review_required` (D-79): a person approves, one at a time or with Approve all.

The law's own words arrive the same way (Alex, 2026-11-13: "it says that the original text
is in english while its actually swedish.. we need to correctly have the original text. and
then we also translate to english by default"). An obligation's title and summary are
bleqq's own wording, and their original is the language they were written in, which is
English across the baseline. The words of the law live in the provision tree (INV-02), so
`new_provision` and `new_provision_version` hold a text to three rules, where it is proposed,
over a correction and at apply:

- **The original is the authority's language.** `originalLanguage` is the language the
  instrument's jurisdiction writes law in (`Jurisdiction.default_language`: Swedish for
  Sweden, Danish, Norwegian, Finnish, Estonian, Latvian, Lithuanian, Dutch, German for
  Germany, Austria and Switzerland, and English for the Union and the United Kingdom), or
  422 `validation_error`.
  A translation is never recorded as the original of the law. A new text of a provision is
  checked against that provision's own instrument.
- **A language is marked for what it is.** `officialLanguages` names the other languages of
  `texts` the authority itself published, as Finland enacts its law in Swedish too: each is
  stored neither as the original nor as machine-made. Only such a language may be named
  (today Swedish beside a Finnish original, and nothing beside any other), so a machine text
  never loses its mark. `isMachine` speaks for every remaining
  text, which stays labelled machine-made whoever approves, and the original is never marked
  as anything else (naming it, a language with no text, or one the authority does not publish
  in, is 422 `validation_error`).
- **A provision names the obligations that cite it.** `obligations` is their stable keys, at
  most `PROPOSAL_PROVISION_MAX_OBLIGATIONS` as the list is sent, a repeat being merged into
  one, each a shared obligation in force under the same
  instrument (422 `unknown_key` names one that is not) and sourced like every fact. A
  reviewer's correction may change the list or clear it. Approval
  writes one `obligation_provision` row per pair in the same library write as the provision
  or its new text, leaves a pair the library already holds, and names the keys it tied on the
  provision's audit row. Nothing else writes those rows.

A provision's key may end in one slash and its place in the instrument, as the seeded library
keys them (`fffs-2017-2/9-6`); the part before the slash is then its own instrument's key,
or 422 `validation_error`. Approval is unchanged: a person's, never an agent's (D-79).
The baseline's provisions sit in `apps/library/baseline/provisions/`, one file per tranche,
produced by script from the official sources; the filer files each as a `new_provision` once
the library holds its instrument and every duty it names, and an approved duty queues the
filing as an approved instrument does. PRO-S20 proves it.

The baseline's corrections of its own duties, found when every duty was read beside the
law it cites (`docs/reviews/law-text-2026-11-13/duty-reading.json`, D-144), sit in
`apps/library/baseline/corrections/`, one file per tranche. The filer files each as a
`new_obligation_version` of the held duty once every provision it names is held, under the
retry key `baseline:correction:<key>:<content hash>`, and never while a version of that duty
is open in the queue or once these words were decided. The proposal's one line carries the
entry's title and its reason, since a proposal has no field of its own for why. A version
is agent-confirmable, so the demo's confirmer applies them too. PRO-S21 proves it.

A bank's own private records travel the same table but never the console: the
server sets the proposal's owner from the target, and a second person in the
same bank approves under `private_records.approve` with a passkey, through the
same apply code and the same four-eyes constraint (D-57, ADR 0050).

One check function guards the standards rules (INV-08, D-35, D-36) on every door into the
library: at `POST /proposals`, at the agent's proposal creation, over a
reviewer's corrections at approval and at apply. A payload is stored when a
proposal is created, so a check only at apply would leave licensed text in the
platform database. It reads the instrument level's kind and the term dimension's kind,
never a key, and answers four codes: `licensed_text` for a provision or provision version
under a standard, or a source on a standard's obligation that is not an https link;
`one_conformance_obligation` for a new obligation under a standard that already holds an
active one; `standard_term_required` for a standard's obligation whose scope would hold no
standard term or two; and `standard_term_only_on_standards` for a standard's term on a law's
obligation, a new one included. The trigger `provision_not_under_standard` (library 0008)
refuses a standard's provision in the database whatever writes it, so PRO-S10 proves the
provision version case on the check itself: there is no standard's provision to version.

The kinds are chunk 2's vocabulary and term kinds plus `new_obligation_version`: a new
summary in force from a date, with the scope terms that come with it. A version may also
carry the obligation's title (`titles`, the original among them), its citation (`refLabel`)
and the provisions it cites (`provisions`, each in force under the obligation's own
instrument, else 422 `unknown_key` naming it, at most `PROPOSAL_OBLIGATION_MAX_PROVISIONS`);
each given replaces that part of the obligation, each left out leaves it alone, and the
approval's audit row holds every replaced part before and after, as it holds the scope
(D-144, Alex 2026-11-13: "Yes, go ahead and fix it, u dont need my approval to get things
right"). Each is a sourced fact; the review screen shows the old and the new title and
citation and the provisions added and dropped beside the summary. `new_instrument` and
`new_obligation` bring a record the library does not hold yet: they name no target, every
fact they set carries an https link as its source, and the proposal's `sourceUrl` becomes
the record's own source. An instrument's regime is a term of the regime dimension, or 422
`not_a_regime` at creation, over a correction and at apply (D-39). Approval writes the
record, a new obligation's first version (naming the proposal, so the proposing side reads
as for any version), the audit row and the re-index in one transaction, and stamps who
confirmed it: `verified_origin` `agent` with the confirming agent, or `user`. An agent's
approval of either still waits for a person (D-79) until the vocabulary and term
provenance lands; the stamp is proven through the apply itself meanwhile. The proposal
keeps its sources field by field; there is no citation table yet. `update_obligation` and
`retire_record` wait for a scenario that needs them, and a watch link never travels as a
proposal (D-64). PRO-S1, PRO-S3, PRO-S5 and PRO-S6 cover the two kinds beside the kinds
they were written for: a source per fact, one transaction with the re-index, four eyes and
the idempotent retry. `new_provision` brings a node of a law's text with its first verbatim
text, sourced like a new record, and `new_provision_version` a later text of a provision
that exists, sourced like an obligation version (proposals 0005). Each writes its version,
naming the proposal, its audit row and the provision's re-index in one transaction. Both may
be corrected; an agent's approval of either waits for a person (D-79), since a provision
version has no column to say an agent confirmed it. A bank's library updates list them
uncut, as a record of the library rather than a duty. A proposal a bank's
own person or agent makes is linked to that bank in `proposal_tenant`, a tenant table, so
the bank can follow its own proposals while the console sees only that one came from a
bank, never who made it.

Deliberately simplified for R1: batch proposals (re-tag, backfill) with a
row-by-row review wait for R2.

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
works. Here that means OWN-03, the bank's own queue: what the bank's own agent filed
for a scope item, and what its compliance officers propose, waits there and never in
the console. A person holding `private_records.approve` approves with a passkey or
rejects with a reason, never the proposer, through the same apply code and four-eyes
constraint as the shared queue (ADR 0050). PRO-S12 moves from chunk 13 to R2 as written.

## 2. Requirements

Priority: MoSCoW (PRD §6). Status: `pending` | `in_progress` | `built` | `verified`.

| ID | Requirement (condensed; full text in PRD) | Priority | Release | Status | SEB edition |
|----|----|----|----|----|----|
| PRO-01 | The review queue is the only way into the library, for agents and people, with a source per changed field | M | R1 | built | changed (SPEC 2) |
| PRO-02 | Approval applies the payload, writes the version, the audit row and the re-index in one transaction; the reviewer can correct scope and wording first; never the proposer | M | R1 | built | changed (SPEC 2) |
| PRO-03 | The queue lives in the platform console; tenants see library updates and can report a problem, which stays inside their bank. A bank's private records are proposed and approved inside the bank and never reach the console (D-50, D-57). R1 builds the platform queue, library updates and the bank's own problem reports; a bank's private records (INV-07, PRO-S12) move to R2 with OWN-03 (PRD 0.7) | M | R1 | built | kept |
| PRO-04 | Batch proposals (re-tag, backfill) with a preview, approved whole or row by row | S | R2 | built | kept |
| OWN-03 | The bank's own queue: approve or reject under `private_records.approve` with a passkey, never the proposer, a reason on reject; platform staff never see it (D-57, D-89) | M | R2 | built | changed (SPEC 2) |

PRO-03 is `built` for R1 (R1 close, 2026-09-24). The console queue, the bank's "Library
updates" screen (`/inventory/updates` over `GET /library-updates`) and "This looks wrong" on
each of its rows, filed through the same report form the obligation card uses and kept
inside the bank, are proven by PRO-S7 at the integration level and by its journey in the
merged batch run. Its last clause, a bank's private records (PRO-S12, INV-07), moved to R2
with OWN-03 in PRD 0.7 and waits for chunk 11; it is named as the cut, not built.

PRO-04 is `built` (c11-proposal-batches-decide, 2026-09-25): a re-tag batch is filed with its
preview and decided row by row, with a rest decision, by a second person holding
`proposals.review` with a fresh passkey. Approved rows rewrite their obligations' scope terms
through `apply()`'s `obligation_scope` branch, inside the proposal door, with an audit row per
row (terms before and after), one naming every row's outcome and the re-index, in one
transaction; PRO-S8 proves it at the integration level. The proposer, who is the person who
asked for the re-tag, is refused with 409 `four_eyes_violation`, and an agent with 409
`person_review_required`; no API key reaches the route. The console screen and PRO-S8's
journey are `c11-fe-console-batch-retag`'s and `c11-e2e-console`'s.

OWN-03 is `in_progress` (d89-proposal-owner, 2026-09-25): a proposal carries `owner_tenant_id`,
set by `logic.create` from its target or, for the bank's own new instrument or obligation,
from the bank the database is scoped to, never from a body; `proposal` is under forced
row-level security in the split shape, so the console reads no owned row
(apps/shared/tests_rls.py); `private_records.approve` belongs to Compliance officer and
Approver; and the bank's own queue, `GET /private-proposals` and `POST
/private-proposals/{proposalId}/approve` and `/reject`, is declared and answers 501 after
loading under row-level security (apps/proposals/tests_private_contract.py). Deciding, and
PRO-S12 whole, are d89-private-records'.

OWN-03 is `built` (d89-private-records, 2026-09-27): the bank's own queue lists its open
proposals oldest first, and a person holding `private_records.approve` approves one with a
fresh passkey or rejects it with a live reason and a note, never the proposer (409
`four_eyes_violation` through the unchanged `proposal_four_eyes`) and never an agent (409
`person_review_required`). Approval runs the same `logic.approve` and `apply` as the shared
queue: a new instrument or obligation takes its owner from the proposal, a bank's own
obligation sits only under a bank's own instrument (422 `validation_error` either way across
the zones), a provision under a bank's own instrument is 422
`private_provisions_not_supported`, and a bank's own obligation is never indexed. The
decision's and the record's audit and outbox rows are written in the bank's zone with the
passkey assertion and never the note. The console, another bank and every key are 404 or
refused, and a support session is refused before the route runs. PRO-S12 and PRO-S15 prove
it (apps/proposals/tests_apply_private.py, tests_private_approval.py). PRO-S15's journey
(d89-e2e-journey) decides two instruments tenant A's own agent reports into the seeded
research: a reader is refused the queue, the console neither lists nor opens them, the
approver approves one with a passkey and rejects the other with a reason, and tenant B's
approver finds nothing at the address.

OWN-05 is `built` (d89-controls, 2026-09-27; D-99): `new_control` is a control of one of the
bank's own obligations in force, named by its stable key, with a name and an optional
reference, each sourced by an https link. It is only ever the bank's own (`owner_of` refuses
it on the shared door with 422 `validation_error`), names no target, and is filed by the
bank's own agent through the runner beside the obligation (`tenant_agent`; a control of that
name already linked to that obligation is 409 `already_in_our_library`). The bank's own queue
decides it like any record of its own: a person holding `private_records.approve`, a fresh
passkey, never the proposer, never an agent. Approval writes no library row: in the bank's
zone it creates the internal item of the `control` link kind, or reuses the bank's live one of
that name, and links it to the obligation's register entry, each with the register's own
audit row naming the assertion (`private_controls.apply_control`); a live link already there
is 409 `already_linked`, a retired control kind 422 `unknown_key`, and the proposal stays
open. Proven by apps/proposals/tests_private_controls.py and REG-S17.

PRO-S13's journey (pro-s13-journey) runs end to end: the console mints a `library-confirmer`
key with `agent-runs:write` and `proposals:review`, which opens a run, reads the queue and
the detail of the proposal `watch-sweeper` filed through its own key (seeded on
`obl-product-governance`, no other journey's), approves it with the model call behind the
decision and that run, and closes the run. A library editor then finds it under Approved,
applied by the agent and machine-confirmed, and a bank's reader finds version 2 on the card
labelled as proposed by one agent and confirmed by the other. A key of the same agent
without `proposals:review` answers 403 at the queue. The 422 and 404 refusals, the logged
call and the audit row stay proven at the integration level (`test_pro_s13`).

The baseline's proposals are approved from the console queue (console-new-records,
2026-10-01). The queue filters to New instrument and New obligation. The review screen shows
what a new instrument or a new obligation would add, with keys labelled through the reads a
console session may make (the authority keeps its key, since `GET /authorities` needs
`library.read`), and `GET /proposals/{id}` names a new obligation's instrument by the short
name the shared library holds (`instrumentShortName`). On Waiting a reviewer selects rows and
approves them at once: each one still goes through `POST /proposals/{id}/approve`, one after
another, with the same four eyes, passkey step-up and audit row as if it were opened alone.
A flagged proposal, the reviewer's own and a batch cannot be selected. PRO-S17 is its journey.

## 3. Acceptance criteria (from PRD, condensed)

- **AC-PRO1** No API key scope and no tenant role can change a library record
  except through an approved proposal.
- **AC-PRO2** Approving your own proposal answers 409 `four_eyes_violation`,
  for a person and for an agent alike: the same user, the same key or the same
  agent definition on both sides is refused, and the check constraint refuses
  the row on its own.
- **Playbook rules:** `Idempotency-Key` on proposal submission because agents
  retry; a proposal carries the source for every changed field; `proposal_kind`
  and `proposal_status` are kinds in code; rejection needs a reason and is
  audited; apply runs inside `library_write()` in `proposals/apply.py`.

## 4. Test scenarios (Gherkin)

Integration scenarios live in `tests_scenarios.py`; E2E scenarios in
`frontend/tests/e2e/proposals.journey.spec.ts`. Each test carries its scenario ID.
Stubs stay skipped until the feature lands; never delete a scenario without
updating this file.

### PRO-S1 — A proposal carries a source per changed field `@integration` (PRO-01)
SEB edition reads: Read "an agent key" as an agent's machine principal that holds `proposals:write`, or a person who holds proposals.create.
```gherkin
Given an agent key with proposals.write
When it submits a proposal that changes an obligation's summary and scope terms
Then each changed field carries a source reference
And a proposal missing a source for any field answers 422 with code "source_missing"
And a source that is neither an https link nor a provision of the library is refused
And a source given for a field the proposal does not change is refused
And the proposal is "Waiting for approval" in the queue
```

### PRO-S2 — No scope and no tenant role can change a library record directly `@integration` (PRO-01, AC-PRO1)
SEB edition reads: A machine principal that holds every scope, and an organisation administrator who holds every organisation permission, write to a library route. Each request answers 403 or the route does not exist.
```gherkin
Given an API key with every scope and a tenant admin holding every tenant permission
When either writes to an instrument, provision, obligation, version or library vocabulary route
Then the request answers 403 or the route does not exist
And the only path that leaves a library change is an approved proposal
```

### PRO-S3 — Approval applies payload, version, audit row and re-index in one transaction `@integration` `@e2e` (PRO-02)
```gherkin
Given a proposal changing an obligation summary
When a library editor who is not the proposer approves it
Then a new summary version exists with the stated effective date
And the audit event, the outbox event and the search chunk update are in the same transaction
And the obligation shows "version 2" with "Show what changed"
When the re-index step fails
Then nothing was applied and the proposal is still waiting
```

### PRO-S4 — The reviewer corrects scope and wording before approving `@integration` `@e2e` (PRO-02)
```gherkin
Given a proposal with a scope term the editor disagrees with
When the editor edits the scope and the wording in the review screen and approves
Then the applied version carries the corrected values
And the proposal keeps both the proposed and the applied payload for the audit trail
```

### PRO-S5 — Approving your own proposal answers four_eyes_violation `@integration` `@e2e` (PRO-02, AC-PRO2)
```gherkin
Given a library editor who submitted a proposal
When they approve it
Then the request answers 409 with code "four_eyes_violation"
And the check constraint on the proposal table refuses the row on its own
And the screen shows "A second person has to approve this"
```

### PRO-S6 — A retried submission with the same Idempotency-Key creates one proposal `@integration` (PRO-01)
```gherkin
Given an agent submitting a proposal with Idempotency-Key "run-42-obl-7"
When the same request arrives twice
Then one proposal exists and the second call returns it with 200
When the same key arrives with a different payload
Then the request answers 409 with code "idempotency_conflict"
```

### PRO-S7 — The queue is in the console and tenants see updates and report problems `@integration` `@e2e` (PRO-03)
SEB edition reads: There is one sign-in: a person without proposals.review gets 403 on the review routes, and an editor of SEB's library team reads the queue with the source beside the diff. SPEC does not settle who reads a problem report; AUD-S5 says what the .NET backend does today.
```gherkin
Given a tenant compliance officer and a library editor
When the officer opens the tenant app
Then there is no proposal queue and the review route answers 403
When the editor opens the console
Then the queue lists waiting proposals with the source beside the diff
When a proposal is applied
Then the tenant's "Library updates" lists it and "This looks wrong" opens a problem report
And that report is readable inside the bank only: the console has no problem-report surface and no platform session returns it
```

### PRO-S8 — A batch proposal previews and is approved whole or row by row `@integration` `@e2e` (PRO-04)
SEB edition reads: An editor of SEB's library team decides the batch after a fresh Entra ID step-up. The rest is unchanged.
```gherkin
Given a re-tag request that would add "Client money" to twelve obligations
When the editor opens it
Then the preview lists the twelve rows with before and after
When they reject two rows and approve the rest
Then ten obligations change, two do not, and one audit event records the batch with each row's outcome
```

The journey (c11-e2e-console) decides the seeded re-tag of twelve: its proposer, the second
editor, reads it as theirs with nothing to decide; the first editor reads each row's before
and after, rejects two with a reason and approves the rest with a passkey, and reads "10
changed, 2 did not". The server's `four_eyes_violation` is proved on a one-row batch the
first editor files and then tries to decide, which the second editor rejects in the
teardown. A bank's audit log names each row's outcome on its obligation
(`obligation.scope_changed`, `proposal.batch_row_rejected`); the one `proposal.batch_decided`
entry belongs to no bank and no console screen reads it, so the integration test proves it.
A retry finds the seeded batch decided and asks for its twelve rows again, turned around.

### PRO-S9 — A rejection needs a reason and is audited `@integration` `@e2e` (PRO-01)
```gherkin
Given a waiting proposal
When the editor rejects it without a reason
Then the request answers 422
When they reject it with a reason
Then the proposal is rejected, the proposer is notified with the reason and an audit event records it
And the reason list holds the system row "Outside the sector scope", whose usage note names the PRD's sector scope
```

### PRO-S10 — Licensed text and extra obligations never enter a standard `@integration` (INV-08, PRO-01, PRO-02, AC-INV2)
```gherkin
Given the instrument "ISO/IEC 27001:2022" whose level kind is standard
When a provision or provision_version proposal on it is submitted through POST /proposals or the agent API
Then it is refused at creation with 422 "licensed_text" and no proposal row is stored
When a proposal for its conformance obligation carries a field source that is not a URL
Then it is refused at creation with 422 "licensed_text"
When a reviewer's correction adds provision text to a pending proposal and approves it
Then the approval answers 422 "licensed_text" and nothing is written
When a new_obligation proposal adds a second active obligation under it
Then the apply answers 422 "one_conformance_obligation"
When an obligation under it carries no term of an opt-in dimension, or two
Then the apply answers 422 "standard_term_required"
And a provision row inserted under it directly, as a seed would, is refused by the database
```

### PRO-S11 — A standard term never sits on a law's obligation `@integration` (FP-01, INV-08, AC-FP3)
```gherkin
Given an obligation under a level whose kind is not standard
When a new_obligation_version proposal adds a standard's term to it
Then it is refused at creation with 422 "standard_term_only_on_standards"
When a reviewer's correction adds that term to a pending proposal and approves it
Then the approval answers 422 "standard_term_only_on_standards" and nothing is written
When a proposal filed before this rule asks for that term and is approved as it stands
Then the approval answers the same and nothing is written
When a new_obligation proposal under that level carries a standard's term
Then it is refused at creation, and at apply when stored before the rule, with the same code
And a tenant whose regulatory scope names no standard still sees the obligation
```

### PRO-S12 — A private proposal is approved inside the bank and never reaches the console `@integration` (INV-07, PRO-03)
SEB edition reads: The organisation's officer proposes a private instrument and the server marks the proposal private, so the shared queue never lists it and a person who holds only library team roles gets 404 on a fetch. A second person with private_records.approve approves it in the organisation's own queue with a fresh Entra ID step-up.
```gherkin
Given a compliance officer in tenant A who proposed a private instrument
Then the proposal carries owner_tenant_id A, set by the server and not by the request body
And the console queue never lists it, and a library editor's fetch answers 404
When the same officer approves it
Then the response is 409 "four_eyes_violation"
When a second person in tenant A with private_records.approve approves it with a fresh step-up
Then the payload is applied, and the audit and outbox rows are written in tenant A's zone
When a member of tenant A files a proposal against a shared record
Then its owner stays empty and the console queue lists it as before
```

### PRO-S13 — An independent agent confirms a proposal from the same queue `@integration` `@e2e` (PRO-01, PRO-02, AUD-02)
SEB edition reads: The filing agent and the confirming agent are machine principals bound to different definitions, and the confirming one holds `proposals:review`. The audit row names the confirming agent, its definition version, its machine principal and the run, and carries no step-up event.
```gherkin
Given a proposal filed by the agent "watch-sweeper" through its own key
And a second platform key bound to a different agent definition, holding the scope "proposals:review"
When that key reads the pending proposals through the queue route a person reads
Then it sees the same proposal with the same source beside the same diff
When it approves as filed or rejects through the same routes
Then the decision applies exactly as a person's does, in one transaction
And a decision sent without the model call behind it answers 422, and one naming a run of another agent's key answers 404, and neither applies anything
And a correction sent by the agent answers 409 "person_review_required" and applies nothing (review 2026-11-11 S-3)
And the model call behind each decision is logged against the proposal in the run the agent named
And the audit row names the confirming agent, its definition version, its key and that run, and carries no step-up assertion
When it approves a vocabulary proposal from the same queue
Then the list row names the confirming agent and the proposal, every label it wrote is stored machine-made, and the list read names both agents and no person
And a key without the review scope answers 403
And no route under the review scope writes a library row except through apply
```

### PRO-S14 — The same principal can never both propose and approve `@integration` (PRO-02, AC-PRO2)
SEB edition reads: Read "key" as machine principal: the same principal, a second principal of the same definition, and a principal of another definition registered by the same person each get 409 `four_eyes_violation`. A reviewing principal bound to no agent gets 403 `agent_not_bound`.
```gherkin
Given a proposal filed by an agent key
When the same key approves it
Then the request answers 409 with code "four_eyes_violation"
When a second key of the same agent definition approves it
Then the request answers 409 with code "four_eyes_violation"
When a key of another definition, created by the person who created the proposing key, approves it
Then the request answers 409 with code "four_eyes_violation", which the application decides because the constraint cannot read a key's creator (review 2026-11-11 S-6)
When the row is written directly, bypassing the logic
Then the check constraint refuses it for a repeated user, key or agent alike
And it refuses a reviewing key that names no agent, so two unbound keys cannot pass on nulls
And such a key is refused before that, on every route of the queue, with 403 "agent_not_bound"
And a key of a different agent definition approves it and the change applies
```
### PRO-S15 — The bank's own queue decides what its own agent filed `@integration` `@e2e` (OWN-03, INV-07, PRO-03, AC-OWN1)
SEB edition reads: The organisation's own queue lists what its own agent filed, the shared queue never does, and an approver with private_records.approve approves with a fresh Entra ID step-up. The steps about tenant B and a platform session go (PRO-S12 covers a person who holds only library team roles), and no machine principal reaches the approve or reject route.
```gherkin
Given proposals tenant A's own agent filed through runner events for an approved scope item
Then tenant A's own queue lists them, the console queue never does, and a platform session's fetch answers 404
When a member of tenant A without private_records.approve approves one
Then the request answers 403
When an approver with private_records.approve approves it without a fresh step-up
Then the request answers 403 with code "step_up_required"
When they approve it with a fresh passkey assertion
Then the record is applied in tenant A's zone and the audit row names the approver and, as proposer, the run's agent
When they reject another without a reason
Then the request answers 422 and nothing changes
When they reject it with a reason
Then it is rejected, audited, and nothing is applied
And tenant B's fetch of either proposal answers 404, and no API key of any scope reaches the approve or reject route
```
### PRO-S16 — The library baseline arrives through the queue, instruments first `@integration` (PRO-01, PRO-02, INV-01, INV-03, INV-05)
SEB edition reads: "The platform" is SEB's library team, whose baseline agent files. A library editor approves the instrument with a fresh Entra ID step-up.
```gherkin
Given the library baseline holds an instrument the library does not hold, with one duty under it
When the platform files the baseline
Then the queue holds a new instrument proposed by the agent library-baseline, naming a run of it and a source on every field
And the duty waits, because its instrument is not in the library yet
And the run closed as succeeded with the one proposal it submitted, handed to no runner
When a library editor approves the instrument with a fresh passkey
And the platform files the baseline again
Then the duty is proposed under the instrument, and approving it applies it
And filing a third time proposes nothing, because the library holds both
```
### PRO-S17 — A library editor approves the baseline's new instruments from the queue, many at once `@e2e` (PRO-01, PRO-02, PRO-03, AC-PRO2)
SEB edition reads: The editor of SEB's library team approves the selected rows with a fresh Entra ID step-up.
```gherkin
Given the library baseline's agent filed two new instruments, each with duties that wait for it
When a library editor filters the console queue to "New instrument"
Then the address keeps the filter and the queue lists the two instruments
When the editor opens one
Then the screen shows the facts it would add, by their labels, and a source beside every field
When the editor goes back, selects every row on the page and approves them with a passkey
Then each is approved through its own approval and both are listed under Approved
And no duty of theirs waits in the queue yet: their duties are what the next filing adds
```

### PRO-S18 — A library editor approves everything waiting with one passkey, and the worker does the rest `@integration` (PRO-02, AC-PRO2, AUD-01)
SEB edition reads: The editor confirms "Approve all" with one fresh Entra ID step-up, and the worker approves each proposal under that step-up. The run stops when the editor's session ends.
```gherkin
Given the library baseline's agent filed two new instruments, each with a duty that waits for it
And the editor filed a proposal of their own
When another library editor chooses "Approve all" and confirms with a passkey
Then the call answers at once and the worker approves both instruments, each through its own approval under that passkey
And the editor's own proposal still waits, since four eyes never lets them decide it
And the duties the approvals let the next filing add wait for the next decision
And the queue reads the run as finished, with two approved and none refused
```

### PRO-S19 — A regulation's title and summary reach every content language as labelled machine translations `@integration` (PRO-01, PRO-02, INV-05, I18N-01)
SEB edition reads: A library editor approves with a fresh Entra ID step-up. The translator runs on the worker's schedule and asks Gemini on Vertex AI in the EU.
```gherkin
Given a shared regulation whose title and summary the library holds in English only
When the platform's translator runs
Then one proposal of the agent library-translator waits in the queue with the title and the summary in every other content language (Danish, Dutch, Estonian, Finnish, German, Latvian, Lithuanian, Norwegian and Swedish), each sourced by the regulation's own link, from one logged model call in a run of its own
And running it again asks nothing while that proposal is open
When an agent approves it
Then it answers 409 "person_review_required"
When a library editor approves it with a fresh passkey
Then every row it adds is labelled a machine translation and the English stays the original
And the regulation's card lists every language of its name and summary, labelling each machine translation as one; only the name, the authority's own, is ever called the original, since the summary is bleqq's wording (D-142)
And a translation into a language the regulation already holds is refused with "duplicate_key"
```

### PRO-S20 — The law's own words arrive through the queue, in the authority's language, tied to the duty that cites them `@integration` (PRO-01, PRO-02, INV-02, INV-05)
SEB edition reads: A library editor approves with a fresh Entra ID step-up. "A bank" is the organisation.
```gherkin
Given the library baseline holds a Swedish regulation with one duty
And the text of the section that duty cites, in Swedish with a machine translation into English
When the platform files the baseline
Then the provision waits, first for its regulation and then for the duty that cites it
When a library editor has approved the regulation and the duty, and the platform files again
Then one new provision waits in the queue, proposed by the agent library-baseline with a source on every field, Swedish its original
When an agent approves it
Then it answers 409 "person_review_required"
When a library editor approves it with a fresh passkey
Then the library holds the section with its first text, Swedish the original and English labelled a machine translation
And the duty cites the section, and a bank reads both in the regulation's provision tree
And a provision whose original is English under that Swedish regulation is refused with "validation_error"
And filing again proposes nothing, because the library holds the section
```

### PRO-S21 — The baseline corrects a duty's title, citation and cited provisions through the queue `@integration` (PRO-01, PRO-02, INV-02, INV-04)
SEB edition reads: A library editor approves with a fresh Entra ID step-up.
```gherkin
Given the library holds a duty under a Danish order citing its § 12, and the order's § 12 and § 13
And the baseline's corrections give that duty a new title, the citation "§§ 12-13" and both sections, and say why
When the platform files the baseline
Then one new version of the duty waits in the queue, proposed by the agent library-baseline, its one line saying why, with a source on every field
And the review screen's read shows the old and the new title and citation, and § 13 as a section it starts citing
When a library editor approves it with a fresh passkey
Then the duty carries the new title, citation and sections, and the approval's audit row holds what was there before and what came
And a version citing a section of another act is refused with "unknown_key"
And filing again proposes nothing, because the correction was decided
```

### PRO-S22 — A proposal that cites a page the source gateway flagged carries the flag, whatever the agent reports `@integration` (PRO-01, AGT-07)
```gherkin
Given an agent's machine principal with an open run
And the source gateway fetched a page under that run and its screen flagged it "embedded_instructions"
When the agent files a proposal under that run whose fieldSources name the page, written with an upper-case host, the port 443 and a fragment
Then the stored proposal's risk flags hold "embedded_instructions", and so does the audit row of the filing
And a proposal whose sourceUrl is the address the flagged fetch ended at after a redirect carries the flag too
And a proposal that cites a page the gateway fetched clean, or a page flagged under another run, carries no flag
When the agent files a batch under that run and one row's source is the flagged page
Then the batch carries the flag
Given a machine principal bound to no agent, which names no run
When it files a proposal citing a page the gateway flagged for that same principal within the fetch retention window
Then the proposal carries the flag
And a page flagged for it longer ago than the retention window, or flagged for another principal, adds none
And a person who cites the same address files a proposal with no flag from the gateway
```

### PRO-S23 — A flagged proposal is decided by a person, and an agent may only reject it `@integration` (PRO-02, AGT-07)
```gherkin
Given an open proposal filed by an agent whose only risk flag came from the source gateway
When the confirming agent, of another definition, approves it under its own run
Then the API answers 409 "risk_flagged", the proposal stays open and the library is unchanged
When a library editor starts approve all on the queue
Then the flagged proposal is left out of the run and a clean one filed beside it is taken
When a library editor without a fresh step-up approves the flagged proposal
Then the API answers 403 "step_up_required"
When a library editor approves it with a fresh Entra ID step-up
Then the proposal is approved and the library holds the record
And the confirming agent may reject another flagged proposal, with a reason
```
