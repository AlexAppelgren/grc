# governance — Audit, AI governance and the platform console

> **App spec.** Source: `PRD.md` Module AUD (AUD-01–AUD-04, AC-AUD1) and ADM-02,
> playbook 4.3 (`record()`, `AppendOnlyModel`), 14 (mixed tables), 16 (`ai_generation`),
> `docs/inputs/INPUT_DELTAS.md` §6.
> The PRD is the source of truth; on any conflict the PRD wins. Update this
> file whenever the PRD version bumps or a feature lands.

## 1. Business / user context

Every decision is logged. `record()` in `apps/shared/audit.py` is the only way
to write an `audit_event` and its `outbox_event`, in the same transaction as
the change, with a user, agent or system actor, the subject with its title at
the time, a summary, before and after values, and the step-up assertion when
one was used. The table is append-only: the model raises on update or delete,
and a trigger makes that true on Postgres, with a `SET LOCAL cw.maintenance`
escape hatch for a conscious fix that only the schema owner, in a migration, can
use: the trigger ignores the setting when the application role is running.

Every model output is logged in `ai_generation` with purpose, model, version,
input reference, output, citations, review state and feedback. A problem report
stays inside the bank that filed it: no bleqq editor, other bank, agent or model
reads it, and a library error reaches the library instead through the watch
agents' re-check and a proposal (D-50, ADR 0043).

The access log of the agents a bank runs itself (ACC-08, acc-entries-and-log) is here
too: `agent_access_call`, one row per call an agent access credential makes, written after
the response by `apps/governance/access_log.py` and read on the entry with
`GET /agent-access/{entryId}/calls`. It names the credential, the entry, the person a
personal token acts as, the tool, the filters (names, and values only when they are keys),
the record count, the scopes and the entry's term scope, the time and the status, never
the content. It is a tenant ledger, append-only by trigger under forced row-level security:
the D-53 purge deletes a row whole ten years after it was written, and nothing else
changes or removes one. A call refused for its rate is in the security log instead.

Since PRD 0.4 (Alex, 2026-09-20, D-62 and ADR 0054) a library proposal may be
confirmed by an independent agent rather than a person, so the audit trail
carries decisions nobody signed with a passkey. Nothing about `record()`
changes: the actor is the agent, the row names its definition, its version and
the key it used, the assertion id is null because a key cannot step up, and the
same decision is logged in `ai_generation` where a model produced it. The
console's queue is the surface the platform reads that trail on, and where a
person takes a proposal over.

The platform console lives here too: library vocabularies, sources, languages
and jurisdictions, agent definitions, the proposal queue, evaluation sets,
tenants and plans, support access and system health. It has no problem-report
surface. Each bank's usage figures, failed jobs and stream lag are read through
one SELECT-only window on two tables that hold numbers, kinds and times only,
and every such read writes a platform audit row naming the screen and the
filters, never the figures (D-59, ADR 0052).

Nothing is overwritten, with the two deletions CLAUDE.md §5 names. Ten years
after a record was last used, the daily purge deletes it whole — a closed case
with its children, a removed piece of evidence, or the tenant's audit, published
outbox and login rows — through one database function owned by the schema owner
whose cutoff can never be younger than a year (D-53, ADR 0046). The second is
tenant exit (D-56).

Deliberately simplified for R1: retention with a purge is R3.

PRD 0.5 (D-72, ADR 0057) adds the switch that lets a bank's own register leave its
zone at all. Tenant reach is off until two different people holding
`security.manage` request and approve it, each with a passkey, never both by the
same person: it is an egress decision about the bank's confidential judgement, so
it carries the four eyes exports and tenant exit already carry. Turning it off
stops every agent access entry at once, which is the single lever a security
function reaches for at three in the morning. Under it a tenant admin enables
reach per entry, and with the tenant switch off every entry is library-only
whatever its own setting says. Every agent access call is logged here with the
credential, the entry, the person where the credential is personal, the tool, the
filters, the record count, the scope applied and the timing, and never the
content or the question.

## 2. Requirements

Priority: MoSCoW (PRD §6). Status: `pending` | `in_progress` | `built` | `verified`.

| ID | Requirement (condensed; full text in PRD) | Priority | Release | Status | SEB edition |
|----|----|----|----|----|----|
| AUD-01 | Append-only audit log written with every change: actor (user, agent, system), action, subject with its title at the time, summary, before and after | M | R1 | built | kept |
| AUD-02 | AI output log with model, version, purpose, citations, review state and feedback | M | R1 | built | changed (SPEC 2) |
| AUD-03 | A problem report stays inside the bank that filed it and nobody outside reads it; the loop to the library is closed by the watch agents' re-check, which proposes the correction (D-50) | S | R1 | built | kept |
| AUD-04 | Retention: a record is deleted ten years after its last use. The purge never updates an append-only row, deletes one only past that age, and runs through one database-guarded path (D-53) | S | R3 | pending | kept |
| ADM-02 | Platform console: library vocabularies, sources, languages and jurisdictions, agent definitions, proposal queue, evaluation sets, tenants and plans, support access, system health (coverage, runs, outbox lag, failed jobs with retry, and each bank's usage figures through one audited read of numbers only). No problem-report surface (D-50, D-59). R1 built the proposal queue, library vocabularies, Change facts, sources, evaluation sets, tenants and agent keys; agent definitions come in chunk 11 and support access in chunk 8 (R2), jurisdictions in R2, proposed on the vocabularies screen (ADM-S18) while languages stay a read-only list the seed files (D-94), plans and system health in chunk 14 (R3) | M | R1 to R3 | in_progress | changed (SPEC 11) |
| ACC-08 | Tenant reach is requested and approved by two different people holding `security.manage`, each with a passkey; a tenant admin then enables it per entry. Off means off for every entry. Every call is logged with its credential, entry, tool, filters, record count, scope and timing, never content | M | R2 | built | changed (SPEC 2) |

## 3. Acceptance criteria (from PRD, condensed)

- **AC-AUD1** Every mutating request leaves an audit row in the same
  transaction, and the table rejects update and delete.
- **Mixed tables** (`audit_event`, `ai_generation`, `problem_report`,
  `outbox_event`, `api_key`) show library rows to everyone and tenant rows to
  their tenant, and accept a write only in the zone the session is in: a bank
  session writes its own rows, a session with no tenant the platform's.
- The tenant audit log (`GET /audit-events`, `audit.read`) shows the tenant's
  rows and, of the rows without a tenant, only a change to a library record
  (authority, instrument, provision, obligation, vocabulary, taxonomy term)
  made by an agent, the system or platform staff. Proposal rows and platform
  sign-ins and code requests without a tenant never reach a tenant.
- The audit-on-write guard fails a mutating route whose scenario wrote no
  audit row.
- System health shows source coverage, runs, outbox lag and failed jobs with
  retry; `/health/` answers 503 with the failing component named.
- Retention is a tenant setting; the purge removes what it may and reports
  what append-only tables kept.

## 4. Test scenarios (Gherkin)

Integration scenarios live in `tests_scenarios.py`; E2E scenarios in
`frontend/tests/e2e/governance.journey.spec.ts`. Each test carries its scenario ID.
Stubs stay skipped until the feature lands; never delete a scenario without
updating this file.

### AUD-S1 — Every write leaves an audit row and an outbox row in the same transaction `@integration` (AUD-01, AC-AUD1)
```gherkin
Given any mutating request in the scenario suite
When it commits
Then an audit_event exists with actor kind, action, subject kind and id, the subject's title at the time, a summary, before and after values
And an outbox_event exists in the same transaction
When record() raises after the change
Then the change is rolled back too
And a mutating route with no scenario, or one that wrote no audit row, fails the guard
```

### AUD-S2 — The audit table rejects update and delete `@integration` (AUD-01, AC-AUD1)
SEB edition reads: The .NET backend has no ORM guard. The database trigger refuses update and delete from the application role, and only the migrator may set `cw.maintenance`, inside a migration.
```gherkin
Given an audit event row
When the ORM updates or deletes it
Then AppendOnlyModel raises
When raw SQL updates or deletes it
Then the trigger raises
When SET LOCAL cw.maintenance is set inside a migration's transaction
Then the statement runs and the maintenance intent is visible in the transaction
When the application role sets it instead, in either letter case
Then update and delete are still refused
```

### AUD-S3 — The audit log screen shows who did what, with before and after `@e2e` (AUD-01)
SEB edition reads: An event completed with a step-up shows that an Entra ID step-up was used.
```gherkin
Given a tenant member with audit.read and a record changed with step-up
When they open the audit log and filter by that record (a case, once chunk 9 exists)
Then each row shows actor, action, subject title, time and a diff of before and after
And an event completed with step-up shows that a passkey was used
```

### AUD-S4 — Every model output is logged with its review state `@integration` `@e2e` (AUD-02)
```gherkin
Given a So what draft, an Ask answer and an agent classification
Then each has an ai_generation row with purpose, model, version, input reference, output, citations and review state pending
When a person in bank A confirms the So what on their case
Then bank A reads the row's review state as confirmed with the person and time
And bank B, which has not confirmed its own copy, reads the same row as a draft
And nothing on the shared row is written
When a person marks an answer as wrong
Then feedback is stored on the row
And a holder of ai_log.read can list the rows for their tenant, narrowed to one record
```

A library "So what?" is one row every bank reads and none may move (ruling I), so its
review state is computed for the reading bank from that bank's own `change_case`
(`so_what_confirmed_by`, `so_what_confirmed_at`), and nothing shared is written (D-62).

`test_aud_s4` proves the integration half over the three producers as they ship: the
"So what?" and the `scope_suggestion` a run files with `createChange`, and a bank's Ask
answer. AUD-S4's journey on the AI log screen is green, so AUD-02 is `built` (R1 close, 2026-09-24).

### AUD-S5 — A problem report stays inside the bank that filed it `@integration` `@e2e` (AUD-03)
SEB edition reads: A problem report stays inside SEB and its text reaches no log, no outbox payload and no model. In the .NET backend the reporter reads their own report and a holder of proposals.create reads and closes every report; SPEC does not yet say who in SEB may read one.
```gherkin
Given a reader in tenant A reported "This looks wrong" on an obligation
Then the report is readable by tenant A only, and the dialog says so: bleqq is not told, and the watch corrects the library
When a library editor, another tenant, an API key or an agent asks for it
Then each answers 403 or 404, and the console has no problem-report surface
And the report's text reaches no log, no Sentry event, no outbox payload a webhook or SIEM stream carries, and no model
When the watch agents' re-check proposes the correction and an editor approves it
Then tenant A sees the corrected record under "Library updates"
```

### AUD-S6 — The purge deletes ten years after a record's last use and never updates a ledger row `@integration` (AUD-04)
SEB edition reads: The rows are the organisation's. The .NET backend does not hold the purge yet.
```gherkin
Given a case closed eleven years ago, evidence removed eleven years ago, audit rows of both ages, and footprint history
When the daily purge runs
Then the case with its children, the evidence file and row, and the tenant's audit, published outbox and login rows past ten years are deleted whole
And rows inside the period stay, footprint history is kept for the tenant's life, and no library table is touched
And no ledger row is ever updated, only deleted
And the run writes one retention run row and one audit row with counts only, and running it twice changes nothing more
```

### AUD-S7 — Mixed tables show library rows to everyone and tenant rows to their tenant `@integration` (AUD-01)
Not in the SEB edition: SPEC 2.
```gherkin
Given audit events for a library change an approved proposal applied and for tenant A's own work
When tenant B reads the audit log
Then it sees the library event and not tenant A's
When the row-level security guard enumerates the mixed tables
Then each reads "shared or mine", enabled and forced
And each accepts a write only in the zone the session is in
```

### ADM-S4 — The platform console offers each surface to the platform role that owns it `@integration` `@e2e` (ADM-02)
SEB edition reads: The library editor and the platform admin are roles of SEB's library team, and each surface answers to the role that owns it, as written. The tenants list, creating a tenant and re-issuing an enrolment do not exist.
```gherkin
Given a library editor and a platform admin
When each of them calls every console destination and endpoint that exists
Then the proposal queue, its detail, approve and reject answer to the library editor and 403 the platform admin with requiredPermission "proposals.review"
And the tenants list, creating a tenant and re-issuing an administrator's enrolment answer to the platform admin and 403 the library editor with the permission each wanted
And the search evaluation set's questions, adding one, its runs and its baseline answer to the library editor and 403 the platform admin with requiredPermission "eval.manage"
And the library editor filters the evaluation set by language, reads each baseline metric as "Unrecorded" until one is recorded, and adds a question the page marks as not yet in the release gate
And a batch proposal's preview and its decision answer to the library editor and 403 the platform admin with requiredPermission "proposals.review"
And the agent definitions, one definition, publishing and retiring its versions, its settings and bleqq's runs answer to the platform admin and 403 the library editor with requiredPermission "agent_definitions.manage"
And creating a proposal, whose caller a logic gate decides, 403s the platform admin with requiredPermission named
And each console destination the other role holds is absent from that role's navigation
```

The console the two platform roles now divide between them: a library editor reaches
the proposal queue (a batch's review screen included), the library vocabularies, Change
facts, Sources and Evaluation; a platform admin reaches tenants, Agent keys and Agent
definitions. Each of the eight is walked by both roles, so a destination one role holds is
proved absent from the other's navigation and its endpoints are proved to answer 403 with
`requiredPermission` named. The journey reads the eight from the navigation registry, and
also proves the server's own 403 on the agent definitions to the library editor and on a
batch to the platform admin (c11-e2e-console).

**A problem report is not a console surface** (Alex, 2026-09-20, item 3). A bank's
report that a library record looks wrong stays inside that bank: no bleqq editor, no
other bank, no agent and no model endpoint reads it, and no console route serves one.
What closes the loop to the agents instead is the library re-check
(`c5-library-recheck`): every watch run compares the library records its sources cover
against those sources and files a correction through the proposal door, which is
AUD-03's chunk 5 answer. AUD-03's own status cell and AUD-S5 are chunk 4's replan and
are untouched here.

The surfaces this scenario does not yet reach, each with what builds it: agent
definitions and platform runs (chunk 11), system health (chunk 14), support access
(TEN-S6) and plans (NFR-S17 to S19). Jurisdictions are reached through the library
editor's vocabularies destination, where a market's labels, retirement and restore are
proposed (ADM-S18); languages are no console surface, a read-only list the seed files
(D-94).

### ADM-S5 — System health names what is wrong `@integration` `@e2e` (ADM-02)
```gherkin
Given the worker is stopped
When a platform admin opens system health
Then /health/ answers 503 with "worker" named and the screen shows it
And source coverage, recent runs, outbox lag and failed jobs are listed with a retry action per failed job
When the worker is back
Then /health/ answers 200 with every component ok and the worker ping bounded
```

### ADM-S6 — A tenant is created from the console with its first administrator invited `@integration` `@e2e` (ADM-02, ID-01, TEN-01)
Not in the SEB edition: SPEC 7.
```gherkin
Given a platform admin with tenants.manage
When they create a tenant with only a name and the first administrator's address
Then the tenant exists with its system roles, its own vocabularies and a short name derived from that name
And it carries no default language and no content language yet, so its onboarding "profile" step is open
And the console's tenant list holds it
And one pending administrator invitation is sent to that address
And the creation is audited in the new tenant's own log
When they create another tenant whose name derives the same short name
Then the second tenant's short name carries a numeric suffix, and both are created
```

### ADM-S19 — The console shows whether a bank's first administrator has joined, and sends the invitation again `@integration` `@e2e` (ADM-02, ID-01)
Not in the SEB edition: SPEC 7.
```gherkin
Given a platform admin with tenants.manage who created a bank from the console
Then the bank's row names the first administrator's address, the invitation pending and when its link stops working
When the link expires unused
Then the row shows the invitation expired
When they send it again
Then a new link goes to the same address, the earlier link stops working
And the row shows the invitation pending with a new expiry
And the resend is audited in the bank's own log
When the person joins
Then the row shows the invitation accepted with when they joined, and sending it again answers invitation_closed
And an invitation sent from inside the bank never shows on the console's row
And a bank this console did not create shows no first administrator, and sending again answers not_found
And without tenants.manage sending again is refused
```

### ADM-S17 — A bank sets its own timezone and languages, not the platform on its behalf `@integration` (ADM-02, TEN-01)
Not in the SEB edition: SPEC 7.
```gherkin
Given a tenant just created from the console, before anyone has touched its profile
When its administrator opens Organisation
Then the profile onboarding step reads as open, the timezone reads "Europe/Stockholm" and no language is set
When they set the timezone, a default language and the content language order, and save
Then the profile step closes and the values are theirs from then on, unreachable from the console
```
Proven at the API alone: TEN-S1 already journeys the same form, the same save and the
same onboarding checklist end to end on a seeded tenant; what this scenario adds is that
a console-created tenant starts with the step open, which a second journey through an
identical screen would not show any differently.

### AUD-S8 — The ledger purge refuses a cutoff inside the floor and a paused tenant `@integration` (AUD-04)
SEB edition reads: There is one organisation and it is never paused, so those steps go, and the one-year floor and the database's refusals stay. The .NET backend does not hold the purge yet.
```gherkin
Given the purge function owned by the schema owner
When it is called with a cutoff younger than one year
Then it refuses and deletes nothing
When the app role calls UPDATE or DELETE on a ledger table itself, or tries to open the maintenance hatch
Then the database refuses it
When tenant B's purge runs
Then tenant A's rows are untouched, because the function filters on the active tenant
When the tenant is paused
Then the run deletes nothing and says so
```

### ADM-S7 — The console reads each bank's figures through one audited window `@integration` (ADM-02)
Not in the SEB edition: SPEC 11.
```gherkin
Given usage rows and a failed job for two banks
When a platform admin with system.health opens the console
Then the figures and the failed jobs of each bank are listed, from tables that hold numbers, kinds and times only
And one platform audit row records the screen and the filters, never the figures
When a platform principal without tenants.manage or system.health reads them, or a tenant is active
Then the window refuses to open
When the admin retries a failed job
Then it is re-queued as a tenant task from its kind, tenant and subject, and the retry writes an audit row in that bank with a system actor
```

Plans and their limits are NFR-S17 to S19; requesting support access to a tenant is
TEN-S6. The address must be the administrator's own: platform staff are separate
accounts, as `bootstrap_platform` requires from the other side.

### ADM-S8 — A deploy's own seeds carry an empty database to a working bank `@e2e` (ADM-01, ADM-02, ID-01, ID-02, TEN-01, FP-02)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a database a deploy has migrated and seeded reference data into, and nothing else
When the owner runs bootstrap_platform and the first platform admin opens the emailed link, enters the code and enrols a passkey
Then they reach the console, whose tenant list is empty rather than broken
When they create the first bank with its administrator's address
And that administrator enrols from their own emailed link, sets the bank's profile and invites a second member
And one of the two requests the first footprint and the other approves it with a passkey step-up
Then the footprint holds the term, and no /api/ call has answered 400 or above undeclared and no page has thrown
And the inventory, the timeline and the watch feed each render their own empty state on a library that has never held a row
And My work, the gaps, the legal entities, the inbox and the bank's agents each open on a bank that has never held a register row, a case or an agent of its own, the empty ones saying so
And the console's agent definitions list the agents the deploy's reference seed filed
```

The journey is `frontend/tests/e2e/coldstart.journey.spec.ts`, tagged `@coldstart`; it
runs on its own stack, booted with `seed_reference` alone (`E2E_COLD_START=1` in
`tests/e2e/support/start-backend.sh`).

### AUD-S9 — An agent's approval is in the audit trail with the agent named `@integration` (AUD-01, AUD-02)
SEB edition reads: The audit event names the agent, its definition version and the machine principal it signed in as. It carries no step-up event, because a machine principal cannot step up.
```gherkin
Given a proposal an independent agent approved with its review scope
Then the audit event names the agent, its definition version and the key it used, not the key's id alone
And the event carries no step-up assertion, because a key cannot step up
And a rejection by that agent is recorded the same way, with its reason (an agent corrects nothing: review 2026-11-11 S-3)
And the model call behind the decision is in the AI output log with its citations and review state
And the audit rows stay append-only: the decision cannot be edited afterwards
```

### ACC-S11 — Tenant reach needs two people, and off means off `@integration` `@e2e` (ACC-08, AC-ACC2)
SEB edition reads: The second person approves with a fresh Entra ID step-up, and the audit rows name each person and the step-up event. Reach is the organisation's one switch.
```gherkin
Given two members holding security.manage and an agent access entry whose own toggle is on
When one of them requests tenant reach and tries to approve it themselves
Then the request answers 409 "four_eyes_violation"
When the second approves it with a fresh passkey assertion
Then reach is on, one audit row names each of them, and the assertion is referenced
When the entry reads the register
Then it succeeds
When either of them switches tenant reach off
Then every register route answers 403 "tenant_reach_off" for every entry, whatever each entry's own toggle says
```

### ACC-S12 — The access log records the call and holds no content `@integration` (ACC-08)
SEB edition reads: Each row carries the machine principal or, for a person's own Entra ID token, the person. There are no service keys and no personal tokens.
```gherkin
Given an entry that asked what applies to a described feature and listed its register entries
When the tenant reads the entry's access log
Then each row carries the credential, the entry, the tool, the filters, the record count, the scope applied and the timing
And the person is named for a personal token and not for a service key
And no row holds the description that was asked, an obligation's text, or any register content
```

### ADM-S18 — A jurisdiction is relabelled, retired and restored by proposal, and the market that mirrors it follows `@integration` `@e2e` (ADM-02, VOC-07, FP-04, I18N-01)
SEB edition reads: A second editor of SEB's library team approves with a fresh Entra ID step-up. The confirming agent is a machine principal of another definition.
```gherkin
Given the seeded jurisdictions and the footprint's jurisdiction terms that mirror them
When a library editor proposes the Swedish label "Konungariket Sverige" for Sweden
Then nothing changes until a second editor approves it with a passkey
And then the jurisdiction and its mirrored term both read "Konungariket Sverige", stamped as a person's confirmation, in one approval
When an agent proposes a relabel and an agent of another definition and key approves it
Then the jurisdiction and its term name both agents, their wording is labelled machine-made, and neither reads as a person's check
When a retirement of Denmark is approved
Then Denmark and its term are retired, the next deploy's seeds leave both retired, and an approved restore brings both back
When anyone proposes a new jurisdiction, or a merge of two
Then it is refused with "validation_error": a jurisdiction's key never changes and the seed alone files one
When anyone proposes a change to the dimension row whose terms mirror the jurisdictions
Then it is refused with "jurisdiction_term_mirrored" when proposed and again when approved
```
Languages stay a read-only list the reference seed files (D-94). The console's vocabulary
screen makes these proposals (`x-console-jurisdictions-fe`): on the jurisdictions it offers a
label per content language, a retirement and a restore, a seeded market included, and never
an addition or a merge. The journey walks the relabel end to end on Finland, whose labels no
other journey reads: an editor proposes new English and Danish labels, the bank's regulatory
scope still reads the old one, a second editor approves with a passkey, and the scope reads
the new one; the labels are put back afterwards, on failure too.

### ACC-S14 — Tenant reach is switched on by two people and off by one `@integration` (ACC-08)
SEB edition reads: Each request, approval and switch-off needs a fresh Entra ID step-up, and each audit row names its person and the step-up event.
```gherkin
Given two members holding security.manage and a bank whose tenant reach is off
When one of them requests tenant reach with a fresh passkey assertion and tries to approve it themselves
Then the approval answers 409 "four_eyes_violation" and reach stays off
When the second approves it with a fresh passkey assertion
Then reach is on, and the request's and the approval's audit rows each name their person and assertion
When either of them switches it off with a fresh passkey assertion
Then reach is off from the next read, with no second person
And a new request rejected by the second person leaves it off
```

### AUD-S10 — The audit log's kind filter offers the kinds this edition writes, and a kind shows only its own rows `@e2e` (AUD-01)
```gherkin
Given the audit log
When a reader opens the record kind filter
Then it offers the kinds this edition writes (role, member, agent identity, session, background event, legal entity or department) and none it lacks (API key, passkey, invitation, support access)
When they choose "Legal entity or department"
Then only rows of that kind are listed
And clearing the filters brings the other kinds back
```
Added for the SEB edition (SPEC 4.3): the kinds that existed only for passkeys, keys, invitations and support access are gone.

### ADM-S20 — A platform administrator reads system health, and nobody else gets in `@e2e` (ADM-02)
```gherkin
Given a platform administrator holding `system.health`
When they open System health from the console
Then they read the events waiting for the worker, and each scheduled job with its last run and whether it works
And a library editor or an organisation administrator gets no link, and the address shows a Restricted screen that names "Needs system health"
```
Added for the SEB edition (SPEC 10): there is no Sentry, so the console shows the worker's state.

### ADM-S21 — A platform administrator hands an event the worker gave up back to it, and the log says who did `@e2e` (ADM-02, AUD-01)
```gherkin
Given an event the worker gave up after its last allowed delivery
When a platform administrator hands it back and confirms
Then it leaves the list of given-up events and the worker delivers it
And the audit log shows "outbox_event.retried" by that administrator
```
Added for the SEB edition (SPEC 10). The journey uses up the one given-up event the seed holds, so a second run needs a fresh stack.
