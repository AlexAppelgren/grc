# Goldfish review of the SEB edition's spec, 2026-12-18

Target: `docs/seb/SPEC.md` (version 1.6, 848 lines). Method: the Elephant-Goldfish Model
(Google, open source, Apache 2.0). Seven reviewers each started with no memory of how the
spec was written. Each one got the spec, a reading list and one persona, and read documents
only: no code, tests, Terraform or workflows. The comprehension reviewer got the spec alone.

Changes to the model, all made on purpose:

- One parallel round in place of five stages in sequence. The convergence rule (two clean
  rounds) has not run, so this is round 1 only.
- No `codebase_details` reviewer, because the request was the specs alone.
- The zoom-out reviewer searched the documents for reuse, not the code.

Reviewer codes used in the finding ids (`<reviewer>-1-<n>`): `zo` zoom out, `ic` inventive
catalyst, `cm` comprehension, `dc` design critic, `st` structural, `sy` style, `ir`
implementation readiness.

Triage: **FIX** means I propose a change to the spec. **CONTEST** means I propose no change,
with the reason. **ALEX** marks a fix or a contest that rests on a decision that is Alex's to
make. Where a finding depends on a fact I have not checked, the row says what must be checked
first. I checked these facts myself before I wrote the triage:

- ACC-08's requirement row is in `backend/apps/governance/app.md`, line 86.
- REP-04 is `changed (SPEC 11)` in `backend/apps/reports/app.md`.
- `identity/app.md` marks ID-07 and ID-13 `removed`, not "Replaced".
- The use-case README says a public register is "read through the source gateway".
- INV-S24 and INV-S25 cite "SPEC 3".
- ADR 0072 says the merged session is not confirmed by Alex in words.
- `library/app.md` says "SPEC does not yet say who in SEB may read" a problem report.

## Summary

| Severity | Findings after merging | FIX | CONTEST | needs ALEX |
|---|---|---|---|---|
| Blocker | 1 | 1 | 0 | 1 (in part) |
| Major | 30 | 25 | 3 | 9 |
| Nit | 1 group (about 30 items) | most | 4 | 1 |

The seven reports held about 120 findings. Many name the same problem, so they merge into
31 findings and one group of nits. Four reviewers found the Blocker on their own, which
makes it the most certain finding of the round.

## Blocker

**G-01. The API cannot tell the web server's token from a tool's read-only token.**
Sources: `ir-1-1`, `dc-1-1`, `zo-1-1`, `ic-1-1`. Sections 4.1 and 4.2.
Under D-159 the web server sends the person's delegated Entra ID token to the API. Section
4.2 makes every delegated token with `scp` read-only and unable to step up. As written, every
write from the browser gets 403 `read_only_credential`.
**FIX.** Say in 4.1 and 4.2 that the API allows writes and step-up only when `azp` is the
web server's client id, and that every other delegated client can only read. Add `azp` to the
claims O-24 must confirm in SEB's real token. **ALEX** in part: the reviewers ask whether the
tool path for people (a D-152 default, not a request from Alex) is needed at all. If it is
not, the rule becomes "only the web server's client", which is simpler.

## Major

### Sign-in after D-159

**G-02. Only section 4.1 knows about D-159.** Sources: `cm-1-1` (raised as a Blocker),
`sy-1-1`, `sy-1-2`, `st-1-2`, `zo-1-2`, `dc-1-3`, `ir-1-2`, `ir-1-4`, `ir-1-5`.
Sections 3, 7 and 10 and O-12 still state the old design as fact, with no marker. Section 15's
"full list of what is not done" leaves out the move, and so does the cut-over in section 12.
The spec also does not split the work between the web server and the API: just-in-time
creation, role sync, `login_event`, `step_up_event`, the origin check, ending sessions,
`/auth/sessions`, the forwarded client address and the routing of `/api/*`. The network rules
forbid what the target needs (the web server to Cloud SQL, Entra ID and KMS).
**FIX.** Write section 4.1 as the target design, with one short "as built today" note. Add
one list of D-159's consequences: routing, firewall, the proxy's host list, the `cw_web` role,
its grants and boot guard, the origin check, the forwarded address and who ends sessions.
Write that the API writes every audit row (the web server calls the API once after sign-in
with the fresh token, and the API creates the person, syncs roles and writes `login_event`).
This keeps "audit through `Auditor.Record` only", which the zoom-out reviewer said the target
breaks. Mark the old sentences in sections 3, 7 and 10 and in O-12, and add the move to
sections 12 and 15.

**G-03. Token lifetime, refresh tokens and offboarding are not specified.** Sources:
`ir-1-3`, `dc-1-4`, `ic-1-2`.
An Entra ID access token lasts about an hour and a session up to 10 or 24 hours, so the web
server needs refresh tokens. Those are long-lived secrets in `cw_web`'s table. The spec does not
say where roles sync (each call writes audit rows, or no call does), and it does not bound how
long a removed person keeps working.
**FIX.** Say that refresh tokens are stored under envelope encryption with KMS, that roles sync
at sign-in and at each token renewal, and that removal takes effect at the next renewal, which
bounds it by the access token's lifetime. Restate O-05 with that bound. Check first: whether
Entra ID access tokens carry `acrs` and `auth_time` for step-up. No reviewer checked it, and
neither have I. It goes in `docs/plans/Verification_Log.md` before the spec relies on it.

**G-04. ID-09 says one admin always stays, and section 4.1 lets Entra ID remove the last.**
Sources: `sy-1-4`, `dc-1-15`, `ic-1-8`.
**FIX.** Mark ID-09 `changed (SPEC 4.3)`. Say that SEB keeps the admin app role on an Entra
group of two or more people, that recovery is an app-role assignment by SEB's Entra admin
(add this to `infra/gcp/ENTRA.md`), and that the app writes a security event when a sign-in
removes the last `members.manage` holder. That event is not built, so section 15 lists it.

### Gaps between the spec and what was built

**G-05. D-160, ADR 0080 and the grouped inventory are missing from the spec.** Sources:
`st-1-3`, `dc-1-12`, `ir-1-6`, `ir-1-7`, and nits from `zo` and `sy`.
The preamble stops at D-159 and ADR 0079. INV-S24 and INV-S25 cite "SPEC 3", which says nothing
about the inventory. `POST /instruments/search` is not in section 7's list of new routes, and
`SEARCH_EXACT_MAX_CHUNKS` has no stated bounds. These are my own misses from the last two
merges.
**FIX.** Add a short part on D-160 and ADR 0080 (the neutral theme, one view grouped by
regulation, search over obligations inside it). Point INV-S24 and INV-S25 to it. Add the route
to section 7 with its body and why the phrase goes in the body, and give the setting's bounds.

**G-06. Section 2 marks invariants "Unchanged" that section 15 says are broken today.**
Sources: `dc-1-5`, `sy-1-6`, `ic-1-7`.
The cases: `step_up_event` is written with no audit row; the load balancer's request logs keep
a query string, search text included (`GET /instruments?q=`, `GET /obligations?q=`); and
Private Google Access reaches another project's bucket.
**FIX.** Mark those rows "broken today, see section 15", and use one wording for the step-up
audit row across sections 2, 4.1 and 15. For the logs, the simplest fix is the inventive
catalyst's: switch off request logging on the load balancer's API backend and keep the
metrics. Check first that the 5xx alert reads a metric and not a log. **ALEX**: whether VPC
Service Controls (O-21) become a condition for go-live.

**G-07. The agents' network reach is stated three ways, and two facts under it are not
verified.** Sources: `sy-1-3`, `cm-1-3`, `dc-1-6`.
Sections 2, 3, 8 and 10 disagree. The claim also assumes that all of Agent Runtime's
traffic goes through the network attachment, and that an agent in europe-west4 can reach an
internal load balancer in europe-north1.
**FIX.** State the reach once, in section 3, and point to it from the other sections.
Research both facts in Google's documentation and record them in the Verification Log before
the sentence stands. If cross-region access needs global access on the load balancer, say so.

**G-08. Section 9 holds the feedback requirements and scenarios, and they have drifted from
`feedback/app.md`.** Sources: `st-1-1` (raised as a Blocker), `dc-1-18`, `sy-1-8`, `sy-1-9`,
`cm` (receiver undefined; P and R columns).
The standard says the spec "does not hold scenarios". FBK-01, FBK-02 and FBK-04 already read
differently in the two places. The entry point has three descriptions and the receiver has
four names. I rate this Major, not Blocker, because nothing breaks: the two copies disagree.
**FIX.** Keep in section 9 only the change, its reason and a pointer to `feedback/app.md`.
Use one name for the receiver.

**G-09. The disposition words do not match the app.md column.** Sources: `st-1-4`, `st-1-5`,
`dc-1-17`, `st-1-15`.
Section 4.3 and NFR-01 use "Replaced". REP-04 reads "removed" in the spec and `changed (SPEC 11)`
in its app.md. The ACC row sends the reader to `agents/app.md`, but ACC-08's row is in
`governance/app.md`. The skill's list of values leaves out `new (SPEC n)`.
**FIX.** Use the column's words, correct the ACC pointer and add `new` to
`.claude/skills/seb-spec/SKILL.md`.

**G-10. Who in SEB reads a problem report is an open hole that section 13 does not list.**
Source: `st-1-6`.
**FIX.** Add an open point (O-25) with a default: the library team reads it. **ALEX** confirms
or changes that default.

**G-11. The use-case README puts the registers on the wrong trust path.** Sources: `dc-1-16`,
`zo-1-11`.
The README says registers are read "through the source gateway", but the spec says they sit
on the worker's `register_hosts` list, which agents cannot ask for. The README's "Schedule"
actor also starts purges, which are not built (AUD-04).
**FIX.** Correct both actor rows.

### Section 15 and the altitude of the spec

**G-12. About a third of the spec is build status that will go out of date.** Sources:
`zo-1-3`, `cm` (section 15 mixes backlog into the spec), several `sy` nits.
Test counts, commit hashes, CLI flags, header names and each setting's value copy facts that
live elsewhere. Section 15 is dated 2026-12-16 under version 1.6 of 2026-12-17.
**FIX, with a partial CONTEST.** Keep section 15's list of what is not done and not proven:
the rule "a spec never claims what the code does not do" needs that list in the spec. Move the
counts, the hashes and the per-setting values to `docs/plans/IMPLEMENTATION_STATUS.md` and
keep the setting names.

### Agents and sources

**G-13. Flag carry-forward has a known hole and a contradiction.** Sources: `zo-1-4`,
`ic-1-4`, `dc-1-21`.
An agent that leaves out a citation of a flagged page passes. "A machine write that names no
run" contradicts "a principal works only under a run it owns". The check also weakens when
`FETCH_RETENTION_DAYS` gets shorter.
**FIX** of the contradiction: check in the code which machine writes carry no run, and state
them or remove the branch. **ALEX** on the open decision already in section 15. My
recommendation is the inventive catalyst's: any flagged fetch marks the run, and the marked
run's approvals go to a person's queue as recommendations, not refusals. This closes the
hole, and a false alarm from the FCA or the FMA then costs one click.

**G-14. The model-call log needs too broad a scope, and its figures come from the agent
alone.** Sources: `zo-1-9`, `ic-1-3`, `ic-1-12`.
**FIX.** Use the source gateway's rule ("its own open run") for
`POST /agent-runs/{runId}/model-calls`, so scope-researcher no longer needs
`agent-runs:write`. **CONTEST** a model gateway for now: it adds a hop and a single point of
failure for all agent reasoning. Research first whether Vertex AI's Data Access audit logs give
usage for each service account. If they do, a reconciliation job is the cheaper check, and it
becomes an open point.

**G-15. 8 of 54 sources give no usable page, EUR-Lex among them, and the spec has no
go-live criterion.** Sources: `dc-1-2` (raised as a Blocker for go-live), `ic-1-5`.
**FIX.** Add a go-live criterion: every allowed source returns text from SEB's network.
**ALEX** on O-23. My recommendation: a reviewed fetch profile for `publications.europa.eu`
alone (its `Accept` and language headers, the http-to-https upgrade on that host only), kept
as data in the allowlist with its own tests. Every other host keeps the strict rule. This
amends ADR 0077, so it needs his decision.

**G-16. Challenge detection knows two vendors, and an empty page passes as a page.** Source:
`dc-1-11`.
**FIX.** Narrow the claim to the two named headers now. Check first in the fetcher whether a
minimum-text rule exists. If not, add a requirement that a fetch with no visible text fails as
`no_text`.

**G-17. `POST /agent-runs` is published, but no agent in `agents-adk` calls it.** Source:
`zo-1-8`.
**FIX.** Check whether any library-team agent outside `agents-adk` needs it. If none does,
remove it from the edition. If one does, say why it stays.

### Operations

**G-18. The worker has no stated scaling and no liveness signal.** Sources: `dc-1-7`,
`ic-1-6`.
The worker runs every schedule, every fetch, the virus scan and all mail. The spec does not
state that a CPU is always allocated, the minimum instance count, how a schedule runs only
once across instances, or any alert when schedules stall.
**FIX.** State the values Terraform sets (read them, do not assume them). Add a heartbeat
alert and an overdue-job alert from `scheduled_job_outcome` as requirements, and list both in
section 15 until they are built.

**G-19. No one checks the connection budget.** Sources: `ic-1-10`, `dc-1-9`.
The sum leaves out the worker, the jobs, the migrator and, after D-159, the web server.
**FIX.** Give the budget for each service and add a Terraform precondition that refuses a plan
over `max_connections` minus a reserve.

**G-20. Rate limits count in each process.** Sources: `dc-1-10`, `ic-1-12`.
With up to twelve API instances, a limit allows up to twelve times its value.
**FIX.** Name which limits are security controls. For those, specify a windowed count in
PostgreSQL inside the write transaction. The rows already carry timestamps.

**G-21. Migrations have no compatibility rule and no way back.** Source: `dc-1-8`.
**FIX.** State an expand-and-contract rule and a manual rollback procedure.

**G-22. NFR-02 is unmeasured where it matters.** Sources: `dc-1-13`, `sy-1-11`.
The 115 ms figure has no "stand-in embedder" qualifier, no real embedding round trip is
measured, no corpus size is estimated, and nothing says what recall the index path gives past
15,000 chunks.
**FIX.** Qualify the figure, estimate the corpus and state a recall target for the index path.
**CONTEST** the claim that the gap is hidden: section 15 already says the measurement used a
stand-in embedder.

### Decisions that are Alex's

**G-23. "Private" has no reader to be private from.** Source: `zo-1-5`.
One organisation with one merged session leaves no one for a private record to be hidden
from, except the models and the index. ADR 0072 says Alex has not confirmed the merged session
in words.
**FIX.** Mark the merged session as unconfirmed in the spec. **ALEX** on what "private" means
in this edition. This is the officer-route question from earlier, still open.

**G-24. D-125, the sole-approver exception, stays.** Source: `zo-1-6`.
**CONTEST** as a spec edit, because D-125 is Alex's own decision. **ALEX**: my
recommendation is to set `FOOTPRINT_SOLE_APPROVER_ALLOWED` to false in SEB's settings. SEB has
many admins, the setting already exists, and this restores four eyes with no code change.

**G-25. The session limits are set in two places.** Source: `zo-1-7`.
**CONTEST.** Conditional Access sign-in frequency forces a new sign-in after a set time. It
does not end an idle session, which is what the in-app idle limit does. The two controls do
different things. The third layer that D-159 brings is handled in G-03.

**G-26. The feedback module is bigger than the ask, and no reader is named.** Sources:
`zo-1-10`, `dc-1-14`.
**CONTEST** the size: the module is built and tested, and a status the sender can see is what
makes a report worth sending. **ALEX** on who reads feedback at SEB and whether it must reach
the people who build the app. That is D-156's open question, and it becomes an open point in
section 13 if it is not one already.

**G-27. A person whose Entra ID account was made again is locked out.** Source: `ic-1-9`.
**FIX** as a requirement: a "relink identity" request that one admin proposes with step-up
and a second admin approves, audited, with automatic linking by address still refused.
**ALEX**, because it adds a privileged operation.

### Words and terms

**G-28. D-152 and D-154 are credited to Alex but are defaults.** Source: `sy-1-7`. **FIX**
after checking the D-rows.

**G-29. "Reader is the default role" conflicts with the no-role rule.** Source: `sy-1-5`.
**FIX** after checking what the code does. Keep the sentence that matches the code.

**G-30. "Vertex AI" has two meanings, and the source-gateway rule is stated four times.**
Sources: `sy-1-10`, `sy-1-12`, `cm`.
**FIX.** One name with one meaning. State the gateway rule once and point to it.

**G-31. Terms that a new reader cannot follow.** Source: `cm` (Majors and nits).
The spec never lists the seven roles. It does not explain D-136, the draft, deploy and publish
steps of an agent, "SEB's own agents", the two meanings of "scope", or the requirement IDs in
sections 4.3 and 11 (no titles). The re-verification stamp, four eyes, register, footprint and
D-125 are not defined.
**FIX.** Define each term where it is first used, list the seven roles, and give each
requirement ID its title.

## Nits

**FIX:**
- the change-log order (1.2 after 1.6) and the "Decided by" entries that are not people;
- the stale decision ranges in the spec's preamble and in PRD row 0.13;
- the invariants table, which leaves out "applies and we comply are separate facts";
- the heading "4.3 Requirements ID as amended";
- the layout of sections 8 and 10, and the hard wraps on nine lines;
- the units of the body limit (KiB and bytes);
- `FETCH_RETENTION_DAYS` and silent flag loss (with G-13);
- "the whole suite" in section 12, step 6 (say whether the allow file must be empty);
- the app accepts subdomains but the proxy matches exact hosts;
- the rule for which `api_key_id` columns were renamed;
- section 12, step 5, which is speculative;
- the style reviewer's wording nits ("made again", "just in time", "believes", "sixth command",
  "SEB 1", "this sandbox" and the others in its report).

**ALEX:** CLAUDE.md section 0 says "D-150 to D-157 and ADRs 0071 to 0077". The fix is plain,
but CLAUDE.md changes only with Alex's approval.

**CONTEST:**
- The accepted-and-ignored `Idempotency-Key` and the seven exports that answer 501. Section 7
  keeps the contract unchanged on purpose, and the frontend's types are generated from it.
  Removing them is a contract change for another time.
- The calendar feed as a `.ics` download. O-06 already holds that question.
- Automating agent version pinning (`ic-1-11`). This is useful, but it is pipeline work and
  not a spec defect. It goes to the backlog.
- A stable `Message-ID` for mail that is sent twice. The inventive catalyst left it out of its
  findings, and SMTP cannot deliver exactly once.

## What happens next

Alex chooses one of these:

- **Resolve findings with agent.** I apply every FIX that does not need Alex, research and log
  the facts marked "check first", and run `requirements_coverage_seb.py` and
  `use_cases_seb.py`. A second goldfish round then runs on the result.
- **I will update doc manually.**
- **Pause review.**

The ALEX items wait for his answers in every case.
