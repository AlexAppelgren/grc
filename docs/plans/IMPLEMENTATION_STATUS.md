# Implementation status

The living ledger of `docs/plans/Build_Plan.md`. Updated at the end of every
chunk, and inside chunk 0 at every Phase 0 item. Status is the truth of
`git log`, not intentions: a row moves only when the commit that earns it is
on `main`.

## Definitions

| Word | Means |
|---|---|
| **implemented** | The code for every requirement in the chunk is on `main`: models with migrations that apply from zero, logic, routes, screens with empty, loading, error and denied states, types regenerated. Nothing skipped, nothing "coming soon" |
| **tested** | Every `@integration` scenario of the chunk is un-skipped and green under `config.test_settings` on Postgres, every `@e2e` scenario is un-fixme'd and green against the real stack, coverage floors hold, and the full pre-push checklist (Appendix D) passes |
| **verified** | Exercised by a person against a running server (the Railway test environment or a local production build): each requirement's `app.md` status cell reads `verified`, and what was cut is named in the commit body and here |

A chunk is **done** when all three hold. `in progress` means at least one
commit for the chunk is on `main`. `pending` means none.

## Chunks

| # | Chunk | Release | Implemented | Tested | Verified | Status | Notes |
|---|---|---|---|---|---|---|---|
| 0 | Phase 0 bootstrap | R1 | 2026-09-19 | 2026-09-19 | | in progress | Checklist below. Verified waits for the owner to boot it (locally or on Railway) |
| 1 | Identity and tenant admin basics | R1 | 2026-09-19 | 2026-09-19 | | in progress | Invitation, code (token-bound on the link path, no email field), passkey enrolment with derived names, passkey sign-in, sessions, step-up, roles from permissions, API keys, security log, members admin, organisation profile. Security review in `docs/security/CHUNK1_AUTH_REVIEW_2026-09-19.md`; F29 (token in request paths) is fixed by e604de7: the invitation token travels in the link's fragment and a request body, never a path. Cut: ID-07, ID-08 (R2), ID-12, ID-13 (R3) |
| 2 | Vocabularies, taxonomy and footprint | R1 | 2026-09-19 | 2026-09-19 | | in progress | Library and tenant vocabularies as rows with rename, reorder, retire, restore, merge and the near-duplicate check; library list writes become proposals (VOC-07); footprint change requests with dry-run preview, four eyes and step-up. FP-03 in progress: the rule exists, the surfaces that apply it arrive from chunk 3. VOC-03 (R2) has a backend and no screen. Cut: the tenant view of its own pending library proposals (moves to chunk 4) |
| 3 | Library and inventory | R1 | 2026-09-24 | 2026-09-24 | | in progress | Closed by `r1-close-and-readiness` over the merged wave-4 batch: `prepush.sh --all` and the full E2E suite green on the close commit. Built: instruments with identity, dates and lineage (INV-01), the provision tree with verbatim versions (INV-02), obligations with facets and diffs (INV-03, INV-04), original-language text with labelled machine translations (INV-05), source link, last-verified date and "this looks wrong" (INV-06), a standard as an instrument per edition with one conformance duty and no standard text (INV-08; INV-S11, INV-S12), the machine-confirmed rendering (INV-S14), the footprint rule over instruments and obligations with the opt-in standards dimension and the regime fold (FP-01, FP-03, FP-S4), and markets with the watched view on the inventory (FP-04, FP-S10, FP-S13). Cut: INV-07, a bank's private library records (R3, chunk 13; INV-S9, INV-S13 and PRO-S12 skipped); the reports' use of the footprint (FP-03, chunk 12). The first standard (ISO/IEC 27001) is a test and E2E seed until the legal question on standard titles is answered (`TODO_FOR_alex.md`). Verified waits for the owner |
| 4 | Proposals and the platform console | R1 | 2026-09-24 | 2026-09-24 | | in progress | Closed by `r1-close-and-readiness`. Built: the console shell and sign-in, the proposal queue and one proposal with four eyes and step-up, the independent agent as the second principal (PRO-S13, PRO-S14, ID-S31, AUD-S9, AGT-S15), the proposal rules for a standard (PRO-S10, PRO-S11), rejection reasons, the tenant's own requests, library updates since the last visit (PRO-S7), the audit read for a bank and for the library (AUD-01), a problem report kept inside the bank with its own list and close (AUD-03, AUD-S5), and the console's tenants, vocabularies, sources, change facts, evaluation set and agent keys (ADM-02's R1 part, ID-S20). D-79's refusal is lifted: an agent may approve a new instrument or obligation (`vocab-agent-confirm`), while `library-confirmer` v2 stays a draft until its evaluation rows exist. Cut: PRO-04 batch proposals (PRO-S8, chunk 11); ADM-02's agent definitions (chunk 11), support access (chunk 8), languages and jurisdictions (R2), plans and system health (ADM-S5, ADM-S7, chunk 14). Open, not cut: H33, whether two agents' keys must come from two people (medium, security-review-c4 M5), waits for the owner's answer. Verified waits for the owner |
| 5 | Watch and the agent API | R1 | 2026-09-24 | 2026-09-24 | | in progress | Closed by `r1-close-and-readiness`. Built: sources and the coverage log with the library re-check that proposes a correction (WAT-01, WAT-S12), one change per reform with its timeline and merges (WAT-02), types, flags, scope and a required regime from vocabularies with suggestions confirmed by an agent of another definition (WAT-03, WAT-S4, D-74), obligation links (WAT-04, WAT-S6), the "So what?" with Rewrite and Confirm per bank (WAT-05, WAT-S7), standards watched from public metadata (WAT-07, WAT-S10, WAT-S11), the agent API from open to close with vocabularies read at run start (AGT-01, AGT-02, AGT-S1, AGT-S3), injection screening and the server-side run budgets (AGT-07, H40, H41), the sector scope and its evaluation gate (AGT-08, AGT-S12), one case per bank per change (CAS-01), agent keys (ID-10), a change's jurisdiction and the feed's watched view (FP-04, FP-S15) and J-4 end to end (AGT-S10). Cut: WAT-06 tenant source requests (WAT-S8, R3, chunk 13); CAS-02 to CAS-08 and J-2 (chunk 9); AGT-03 to AGT-06 and the Sources page's Add, Edit and Check now (chunk 11); console health (chunk 14); no console problem-report surface (removed, D-50). The live classification baseline waits for the D-07 key. Verified waits for the owner |
| 6 | Home, briefing, roadmap | R1 | 2026-09-24 | 2026-09-24 | | in progress | Closed by `r1-close-and-readiness`. Built: Today with what is coming, the lead item, what needs a decision and source health (HOM-01); the weekly briefing and its snapshots (HOM-02); the roadmap's regulatory branch with a date's precision (HOM-03's R1 part); upcoming changes and the revocable calendar feed with its own screen (HOM-04, HOM-S5), writing RFC 5545 as fetched into `Verification_Log.md`. Cut: Today's compliance standing (chunk 8); the roadmap's own deadlines (next reviews and gap targets chunk 8, assessments and actions chunk 9, certificates with TEN-02 chunk 8, HOM-S15), so HOM-03 stays `in_progress`; HOM-05 My work (chunk 8); `Home.decideNow` (Today reads `GET /me` counts); recurrences and briefing feedback. Three confirmations wait for the owner in `TODO_FOR_alex.md`. Verified waits for the owner |
| 7 | Search and ask | R1 | 2026-09-24 | 2026-09-24 | | in progress | Closed by `r1-close-and-readiness`. Built: the hybrid index and its rebuild, search by reference and by idea with one ranked answer, similar records and the per-caller limits (SRC-01, SRC-02); Ask streaming cited statements grounded in the reader's own ranking, flagging pending changes, answering "no answer" without a model call and for any question a standard alone supports, refusing for the bank's AI switch, with the reader's verdict and the budgets (SRC-03, SRC-S4 to SRC-S6, SRC-S9, SRC-S12, J-7); the AI log (AUD-02, AUD-S4); the evaluation set and its release gate (SRC-05, SRC-S8). **The retrieval track of the release gate is not recorded**: it is wired, the baseline reads "Unrecorded" (never zero), and a retrieval regression does not fail CI until `c7-embedder-selection-baseline` runs with the D-09 key; it stays in `TODO_FOR_alex.md`. Cut: SRC-04 saved searches (SRC-S7, chunk 13); SRC-S13, the register's units in search (chunk 8); `POST /eval/runs` (chunk 14); the register filters (chunk 8). Ask on a real model waits for the D-07 key. Verified waits for the owner |
| 8 | Register | R2 | 2026-09-27 | 2026-09-27 | | in progress | Closed by `r2-close-and-readiness` (the R2 close below). Built: applicability per obligation, entity and standard unit by one confirmed person (REG-01, D-75), compliance status per entity kept apart from applicability (REG-02), gaps with risk acceptance (REG-03), history (REG-04), internal links and items, controls among them (REG-05, D-99), the Statement of Applicability per standard and entity (REG-08), recurring duties (REG-07), legal entities with licences and certificates, departments with heads, teams and team membership (TEN-02, TEN-03), member removal with bulk reassignment (TEN-05), support access (TEN-06), My work and participants (HOM-05, COL-04), our own deadlines on the roadmap (HOM-03), vocabulary lists, rules and tagging (VOC-04 to VOC-06). Putting a team in a department, found at the close, was built after it by `ten02-team-department` (2026-09-28), so TEN-02 reads `built`. Left: REG-06 and REG-S9, attestations and waivers, are chunk 13 (R3). PRD 0.3 adds HOM-05, COL-04, REG-08 and the amended TEN-02, TEN-03 and REG-01. HOM-05, COL-04, TEN-02 and TEN-03 sit above the cuttable Should items in the Build plan's list (D-26). D-75 (PRD 0.6) amends REG-01: one compliance person sets applicability after a confirmation dialog, with an audit event and no second approver or step-up; risk acceptance keeps its four eyes. The chunk 8 tasks that file, approve or decide applicability requests are re-planned before the chunk starts (`CHUNK8_TASKS.md`, "Amended by D-75") |
| 9 | Case workflow | R2 | 2026-09-27 | 2026-09-27 | | in progress | Closed by `r2-close-and-readiness`. Built: triage with the one-person close (CAS-02, D-92), assessment with stale writes refused (CAS-03, CAS-08), actions with owner, due date and the sign-off lock (CAS-04), evidence uploaded multipart and scanned by clamd before download (CAS-05, D-101), sign-off with four eyes and a passkey, send-back (CAS-06), the case file (CAS-07), participants on cases (COL-04), J-2 and J-3. Left: CAS-04's ticket export and INT-S3 are chunk 13 (R3); clamd on Railway is Alex's to provision (D-101) |
| 10 | Collaboration | R2 | 2026-09-27 | 2026-09-27 | | in progress | Closed by `r2-close-and-readiness`. Built: comments and mentions on any record a person can read and on My work (COL-01, HOM-05), notifications with preferences, reminders, escalation, the digest and the delegation hop (COL-02), out of office with a delegate (TEN-04, D-95), Create or Suggest where a value is used and the admin's Suggested tab (VOC-03), tags on one record and in bulk (VOC-08). Left: following a record (COL-03, COL-S4) is R3; the `proposal_waiting` and `saved_search_hit` notifications have no producer yet (chunk 13's saved searches); webhook delivery (INT-01) is chunk 13; comment retention is AUD-04's purge, chunk 12 |
| 11 | Tenant-controlled agents, and agent access | R2 | 2026-09-27 | 2026-09-27 | | in progress | Closed by `r2-close-and-readiness`. Built: bleqq's agent definitions and versions as platform configuration (AGT-03, D-102), the agents a bank adds, schedules, pauses, stops and caps (AGT-04), research requests with a bank's capped text as D-98's guarded exception (AGT-05), the runner adapter with its mock and the app as scheduler of record (AGT-06), re-tag batches decided row by row (PRO-04, D-107), the session policy (ID-08), agent access end to end with entries, keys, personal tokens, tenant reach, what applies, the MCP server and the access log (ACC-01 to ACC-09, J-11), and the bank's own records: scope items, the bank's own agent research, its own queue and controls (OWN-01 to OWN-05, INV-07, J-12). Left: the device-bound passkey policy (ID-07, ID-S16, ID-S29) is out of R2 by D-100; the real agent runner and the worker leg that applies its events (H80) wait for the D-07 EU model path; ACC-10 and ACC-S10 are chunk 13 (R3) |
| 12 | Reports, exports, import, exit | R3 | | | | pending | |
| 13 | Integrations and enterprise access | R3 | | | | pending | PRD 0.5 adds ACC-10, the map of which application touches which register entry. PRD 0.7 moves INV-07 to chunk 11 with OWN; private sources (WAT-06) stay here |
| 14 | Hardening and assurance | R3 | | | | pending | |

## Chunk 0: Phase 0 checklist

From playbook 2.2 to 2.5 and the kick-off prompt. The orchestrator ticks an
item when its commit is on `main`. Order matters: later items depend on
earlier ones.

### 2.1 Repo shape and stack
- [x] `docker-compose.yml` and `infra/db/init.sql` (Postgres 16 with pgvector, Redis, roles `cw_migrator` and `cw_app`)
- [x] Exact version pins in `backend/pyproject.toml` and `frontend/package.json` (ADR 0019); deviations recorded there. 2026-09-19: every package moved to its newest release, Django 6.1.1 and TypeScript 7.0.2 included (ADR 0025)
- [x] `agents/` directory with the first versioned definition skeleton (moved to `backend/agents/` in chunk 5, so the API image carries it)

### 2.2 Backend skeleton
- [x] `config/settings.py` with the boot guards of playbook 11.1 (deployed detection, DEBUG, SECRET_KEY, E2E flag, mock adapters, database role, local storage)
- [x] `config/test_settings.py` with a numbered comment per override
- [x] `apps/shared/authentication.py` (`SessionAuth`, `ApiKeyAuth`, `EnrolmentAuth`)
- [x] `apps/shared/permissions.py` (constants, `@requires_permission`, `@requires_scope`, `@requires_step_up`)
- [x] `apps/shared/tenancy.py` (`activate()`, `@tenant_task`, `TenantModel`, `LibraryModel`, `library_write()`)
- [x] `apps/shared/audit.py` (`record()`, `AppendOnlyModel`)
- [x] `apps/shared/vocabulary.py` (abstract `Vocabulary`, generic endpoints)
- [x] `apps/shared/adapters/` (`llm`, `embedder`, `agent_runner`, `mailer`, each with a mock)
- [x] `apps/shared/middleware.py` (request ID, `Server-Timing`), `storage.py`, `health_check.py`, `factories.py`
- [x] `apps/shared/e2e_seed.py` and the `seed_e2e` command (refuses to run deployed)
- [x] Structural guard tests of playbook Section 5, each proven to fail once
- [x] `scripts/compliance_check.py`, `coverage_gate.py`, `requirements_coverage.py`, `contract_drift.py`, `search_eval.py`
- [x] `/health/` checking DB, cache, worker and pgvector, 503 naming the failing component
- [x] `docker-entrypoint.sh`: migrate as `cw_migrator`, idempotent reference seeds with a comment each, gunicorn as `cw_app`
- [x] Sixteen empty domain apps with `apps.py`, `models.py`, `schemas.py`, `logic.py`, `api.py`, `migrations/__init__.py`
- [x] `migrate_from_zero` and `export_openapi` management commands
- [x] `backend/run.sh` and `run.ps1`, `.env.example`, `generate-types.sh`

### 2.3 Frontend skeleton
- [x] `shared/utils/api-client.ts` (one axios instance, bearer, request ID, one-flight refresh, cold-load refresh, `If-Match`)
- [x] `shared/utils/format.ts` and `shared/utils/logger.ts`
- [x] `shared/i18n/` and `messages/<namespace>/{en,sv}.json`
- [x] `shared/navigation/registry.ts` and `require-permission.tsx` with the Restricted screen
- [x] `scripts/build-tokens.mjs` writing `styles/tokens.generated.css` from Green; `styles/brand.css` overriding the brand pair with the placeholders
- [x] `src/styles/theme.css` (`@theme inline`, Tailwind 4 is CSS-first so there is no `tailwind.config.ts`) with semantic colours and the named type scale; numbered sizes generate nothing and ESLint refuses them
- [x] `components/ui/Pill.tsx` and the other primitives from the pill card; `/dev/pills` gallery with the screenshot spec in both themes
- [x] The shell with the phonetic logo (`design/brand/`), light and dark via `next-themes`
- [x] `eslint.config.js` with teeth (no legacy font sizes, no `console.log`, no raw pills, no JSX string literals, E2E imports `test` from `support/api-guard`)
- [x] `vitest.config.ts` with per-directory thresholds; contrast test for every text-on-surface pair including the six tones
- [x] `playwright.config.ts` whose `webServer` boots the real backend and a production Next build; `tests/e2e/support/` (`api-guard`, `passkeys`, `start-backend`)
- [x] `scripts/messages-check.mjs`, `scripts/copy-drift-check.mjs`
- [x] D-04 spike written up in `frontend/docs/D-04-spike.md` and its outcome copied into ADR 0004
- [x] `frontend/tests/e2e/<app>.journey.spec.ts` stubs with `test.fixme()` for every `@e2e` scenario

### 2.4 CI from the first commit
- [x] `.github/workflows/ci.yml` with every gate of playbook Section 9, tiered, a timeout on every job, `pgvector/pgvector:pg16` service, explicit `permissions:`, concurrency, nightly full run
- [x] `.github/workflows/codeql.yml` with `.github/scripts/codeql_gate.py`
- [x] `.gitleaks.toml` extending the default ruleset, dev-only literals and E2E test keys allowlisted exactly
- [x] `.github/dependabot.yml` grouped weekly per ecosystem targeting `main`
- [x] Dependency licence gate and container image scan (MEDIUM and above, Alpine images, ADR 0025)
- [x] Every gate proven to fail once before it is trusted

### 2.5 The document chain
- [x] `CLAUDE.md` per Appendix A, `docs/CONVENTIONS.md`, `.cursor/rules/compliance-watch-rules.mdc`, `README.md`
- [x] `docs/adr/0001` to `0024` and the index
- [x] `docs/plans/IMPLEMENTATION_STATUS.md` (this file), `Implementation_Backlog.md`
- [x] `docs/runbooks/FIRST_RUN_SETUP.md`, `RAILWAY_VARIABLES.md`, `DNS_DOMAINS.md`
- [x] `backend/apps/<app>/app.md` for all 17 apps and `tests_scenarios.py` stubs for the 16 domain apps
- [x] `Verification_Log.md`, `TODO_FOR_alex.md` and `Solution_Design.md` extended
- [x] `docs/inputs/schema.sql` and `data-model.md` present (version 0.3, landed 2026-09-19 09:38 with an updated `INPUT_DELTAS.md`)

### Exit criterion
- [x] The pre-push checklist (Appendix D) passes on the empty app, end to end, including the full `npm run test:e2e` against a freshly seeded backend (2026-09-19: 4 live specs green, 111 stubs skipped, 29 s)

## R1 performance pass (`r1-perf`, NFR-02)

2026-09-23, on `claude/r1w4-r1-perf`, integrated into `main` with wave 4 and confirmed at the R1 close (2026-09-24). Every R1 API operation
and screen has a recorded baseline inside its budget.

- **API:** `backend/perf/routes.py` measures 139 of the 140 operations as the principal that
  calls each in R1 (only `e2eMailOutbox`, E2E-only, is left out); `backend/perf/baseline.json`
  is recorded on a fresh `seed_e2e` slot. Highest p95: `createConsoleTenant` 199 ms (371
  queries, one per seeded role and list), `listObligations` 67 ms, everything else under
  60 ms; search 56 ms against 1.5 s, Ask's first event 51 ms against 2 s. The harness's
  query count read 0 once the connection's query log filled; fixed.
- **Footprint at scale:** on a slot scaled to 3021 obligations and 6431 chunks the
  per-row footprint function put the lists and search over budget. Taxonomy 0008 reads the
  bank's footprint once per query (p95 before and after, 10 samples): `GET /obligations`
  378 to 233 ms, its watched-market view 615 to 241 ms, `GET /instruments` 262 to 119 ms,
  search 903 to 501 ms. The two obligations views are inside budget with little margin; the
  rest of their cost is building each row's scope (its terms and its instrument's reach),
  the next place to look if the library grows past a few thousand obligations.
- **Screens (NFR-S7):** green twice from a fresh seed against `next start`; medians in the
  Measured column of `UI_Implementation_Plan.md`, the slowest the inventory at about 250 ms.
- **Not yet:** real-model and real-embedder timings wait for the D-07 and D-09 keys; the
  load profile and the deployed measurement are chunk 14's.

## R2 performance pass (`r2-perf`, NFR-02)

2026-09-27, on `claude/r2w7-r2-perf-f0h7ud`, built on the nine wave-4 to wave-6 packages it
names. Every R2 API operation has a recorded baseline, the heavy reads are measured at scale,
and what runs over budget is fixed or named in HARDENING.

- **API:** `backend/perf/routes.py` gains three blocks, `r2-perf: chunk 8`, `chunk 9-10` and
  `chunk 11`: 141 R2 operations and 7 second ways of calling one (My work as a department
  head, the inventory filtered by the overlay, what applies, the register reads and MCP with
  a personal token beside an entry's key, search as an entry's key), each as the principal
  that calls it, with a step-up where the route asks for one and the real key or token where
  an agent calls. Heavy calls run at their caps: applicability and a paste at
  `REGISTER_BULK_MAX`, the tagging preview at `BULK_TAGGING_MAX_RECORDS`, the Statement of
  Applicability at Annex A's 93 units, the inbox at 5,000 rows, the evidence upload through
  the mock scanner, the case file export, what applies inside `WHAT_APPLIES_SUMMARY_DEADLINE_MS`
  (about 125 ms median against 2 s). `publishAgentVersion` is the one operation left out:
  it publishes only the next version from a folder the build ships, and no seeded
  definition is one version behind such a folder. `baseline.json` holds all 287 rows,
  recorded on a fresh `seed_e2e` slot (E2E_MODE on). The harness learnt a raw multipart
  body, path converters and a row's variant for this (`perf/harness.py`, tested).
- **Over budget on the seeded slot:** a 100-line paste of units (477 ms p95, H109),
  approving the 12-row batch (378 ms, H111, as its decision row already said), marking 5,000
  notifications read (338 ms, H110) and R1's tenant creation (280 ms, now 521 queries, H112).
  100 applicability answers sit at the edge (244 ms p95). Everything else is inside its
  budget; the slowest R2 reads are what applies, the MCP tool calls and the obligations
  list, all under 170 ms p95.
- **At scale:** a slot of 3,000 obligations, 8,144 chunks, three legal entities, 415 register
  entries, 204 gaps and a 30-person department (391 rows on its My work). Hybrid search took
  5.9 s, 5.1 s of it just-in-time compilation that library 0012's child policies set off;
  JIT is now off on every connection (D-116, H105) and the search answers in 370 ms
  median, 412 ms p95 against 1.5 s. A department's My work read the title of every row;
  it now reads the page's (H106): 130 ms median, 240 to 270 ms p95. Still over: the reader's
  obligations list (270 ms median, 330 ms p95, the footprint judged twice per row through
  library 0012's child policy, H107 and H9) and the roadmap, which has no end without `to`
  (711 items, 634 ms, a product question for Alex, H108). The register reader's filtered
  list (128 ms p95) and a member's own My work (67 ms p95) are well inside.
- **Screens:** every destination reaches its real data inside 500 ms on the merged tree
  (NFR-S7, three green runs against `next start`); the R2 screens' medians are in the UI
  plan, the slowest the inventory at about 340 ms and Today at about 330 ms. The inventory
  had doubled to about 520 ms by reading the closed Filters sheet's terms, scope and duty
  types on landing; it reads them when the sheet opens now (H113). Out of office, which
  joined the registry without a screen budget, has its row.
- **Merged guards:** the merge of the nine packages left six guards red that each package
  had green on its own branch (the agents contract's served list, a participant route both
  gated and ungated, a fixture import in the factories, the chunk 8 to 10 tests writing
  library children from a bank's zone, a publish audit row carrying a typed note, and
  frontend fixtures and catalogs); each is fixed as its package had it. Journeys the chunk 8,
  9 and 11 packages wrote before main's D-104 inventory now walk it: the register's standard
  journeys reach an outside duty through "Show all items", INV-S4's overlay step sets "As of"
  in the Filters sheet, AGT-S6 asks on `/ask`, and the sign-off journeys open a case by its
  stable key as the triage journeys do; AGT-S7, whose runs stay running under the mock
  runner, runs after AGT-S5 and AGT-S6 instead of beside them.
- **Not yet:** real-model and real-embedder timings wait for the D-07 and D-09 keys; the
  load profile and the deployed measurement are chunk 14's.

## R1 close (`r1-close-and-readiness`, 2026-09-24)

R1 (chunks 0 to 7) is implemented and tested on `claude/r1w5-r1-close-and-readiness-6gi2py`,
which starts from `main` at f3b9085 (every wave-2, wave-3 and wave-4 package, shipped green
through CI) and adds only status, ledger and floor changes. Verified is left to Alex: no
requirement reads `verified` until he exercises it on the test deployment.

- **Gates, in one cloud session, not in parallel with any other suite:** `prepush.sh --all`
  green through every gate that runs here: gitleaks over every origin branch, CI tiers,
  osv-scanner, `npm audit`, licences, CodeQL for Python and JavaScript with the accepted
  fingerprints, migration drift and the graph from zero, the backend suite under coverage
  (2081 tests, 1959 run, 122 R2 and R3 stubs skipped; aggregate 97.5%) and every floor,
  ruff, mypy, compliance lint, requirements coverage, contract drift, the API documentation
  gate, search evaluation, OpenAPI and TypeScript drift, the frontend's lint, typecheck,
  coverage, messages, copy drift and build, the full E2E suite (113 passed; the 64 skipped
  are exactly the 64 `test.fixme` journeys, every one R2 or R3) and `@coldstart`. The two
  container builds and their Trivy scans need Docker, which the session does not have; CI
  runs them on `candidate`.
- **No R1 route answers 501:** no production module produces `not_built` any more (a grep
  over `backend/apps` and `backend/config` finds it only in tests that pin its absence), and
  `backend/perf/routes.py` exercised 139 of 140 operations against a seeded stack.
- **No R1 scenario skipped, no R1 journey fixme:** the 122 skipped integration scenarios and
  the 64 fixme journeys all name a chunk from 8 to 14. Requirements coverage is green.
- **API documentation:** `backend/scripts/api_docs_pending.txt` has no entry line.
- **Status cells:** every R1 requirement reads `built`, except HOM-03 (our own deadlines,
  chunks 8 and 9), ADM-01 and ADM-02 (their R2 and R3 parts), which read `in_progress` with
  the cut named in their `app.md`.
- **Hardening:** every medium or higher row reads fixed with its proof, or is a cut Alex
  accepted: H33 (security-review-c4 M5), accepted on 2026-09-24 (D-89).
- **Owner-blocked:** the D-07 model key, the D-09 embedding key and the retrieval baseline
  (the retrieval track of the release gate is **not recorded**), the test deployment, and
  legal on standard titles; listed first in `docs/TODO_FOR_alex.md`.

## R2 close (`r2-close-and-readiness`, 2026-09-27)

R2 (chunks 8 to 11) is implemented and tested on `claude/r2w8-r2-close-and-readiness`, which
starts from `main` at 85fe808 (every wave-1 to wave-7 R2 package, shipped green through CI)
and adds status, ledger and floor changes, and the removal of stale "answers 501" sentences
from the published descriptions. Verified is left to Alex: no requirement reads `verified`
until he exercises it on the test deployment.

- **Gates, in one cloud session, not in parallel with any other suite:** `prepush.sh --all`
  green through gitleaks over every origin branch, CI tiers, osv-scanner, `npm audit`,
  licences, CodeQL for Python and JavaScript with the accepted fingerprints, migration drift
  and the graph from zero, the backend suite under coverage (4104 tests, 4068 run, 36 R3 and
  named-cut stubs skipped; aggregate 97.9% over 28864 statements) and every floor, ruff,
  mypy, compliance lint, requirements coverage, contract drift, the API documentation gate
  and search evaluation. It then stops, as the plan expects, at "OpenAPI/TS: artefacts match
  the contract": the only drift is the regenerated descriptions of this package's edits,
  which the integrator commits (a cloud session never does). With the regenerated artefacts
  left uncommitted in the tree, that gate is green and the run continues: the frontend's lint,
  typecheck, coverage, messages, copy drift and build green; the full E2E suite red in a run
  whose seed was taken at 23:58 in Stockholm and whose journeys ran after midnight (13
  date-anchored journeys a day apart, H114). Re-run after midnight: 187 passed and NFR-S7's
  Today at 504 ms against 500 (H115); the next full run green, 188 passed and the 15 skipped
  exactly the `test.fixme` journeys, none flaky; `@coldstart` green. The two container builds and their
  Trivy scans need Docker, which the session does not have; CI runs them on `candidate`.
- **No R2 route answers 501:** the only `not_built` left in production code is `POST
  /exports` for the kinds chunk 12 builds (R3); the case file export is built. Descriptions
  that still said a built route answered 501 are corrected.
- **No R2 scenario skipped, no R2 journey fixme, except named cuts:** the 36 skipped
  integration scenarios are R3's, plus REG-S9 (chunk 13), ACC-S10 (chunk 13), COL-S4 (R3) and
  ID-S16 and ID-S29 (out of R2 by D-100). The `test.fixme` journeys are R3's (ADM-S5, WAT-S8, SRC-S7, REP-S1, REP-S2, REP-S4, REP-S5, INT-S1, INT-S3, INT-S4, NFR-S17, NFR-S19), REG-S9 (chunk 13) and COL-S4.
  Requirements coverage is green.
- **API documentation:** `backend/scripts/api_docs_pending.txt` has no entry line.
- **Contract drift:** the 22 pending lines are all chunk 12 to 14 (R3); the internal-link
  operations moved to `INPUT_DELTAS.md` as a deliberate shape.
- **Status cells:** every R2 requirement reads `built`, except TEN-02 (no route puts a team
  in a department, found at the close; built since by `ten02-team-department`), ID-07 (out of R2 by D-100), and ADM-01 and ADM-02,
  whose R3 parts are named in their `app.md`.
- **Coverage floors:** 51 R2 modules join `coverage_gate.py` at the file's margins; no
  earlier floor moved. **Test weights:** `test_module_seconds.json` re-measured over the whole
  suite on four workers, per module (each TestCase class timed in its worker, set-up
  included), 3404 worker-seconds over 261 modules; dealt to the ten CI shards they come out even at about 340 seconds each.
- **Hardening:** H1, H2, H3, H4, H8, H12, H38 and H100 checked against code and test and
  marked fixed; H114 (an E2E run across the tenant's midnight) and H115 (Today near its
  screen budget under load) added. Open at medium or higher: H80 (high when a real runner is switched on;
  latent, since only the mock runs), H107 and H108 (performance, H108 waits on Alex).
- **Owner-blocked:** clamd on Railway (D-101), the D-07 model key and EU path, the D-09
  embedding key and retrieval baseline, the test deployment and legal on standard titles;
  listed first in `docs/TODO_FOR_alex.md` ("R2 is closed").

## The library baseline (`claude/library-baseline`, 2026-10-01, D-118, ADR 0065)

The shared library's starting inventory, researched on 2026-09-30 and 2026-10-01 and filed
through the proposal door, so a bank's first scope setting meets real law instead of an
empty library (PRO-01, PRO-02, INV-01, INV-03, INV-05, WAT-01).

- **Built:** 24 tranches in `backend/apps/library/baseline/` (544 instruments, 1,894 duties;
  EU, Sweden, Denmark, Norway and Finland, market abuse and financial sanctions included),
  every fact a row in the Verification log; `check_baseline.py` and
  `apps/proposals/tests_baseline.py`, which files and approves the whole baseline; the
  platform agent `library-baseline` (v1, no model), filed by the beat every
  `LIBRARY_BASELINE_FILING_MINUTES` and by `manage.py file_library_baseline`, which also
  registers the fifteen pages in `sources.json`; the instrument level
  `government_regulation` and the issuers it needed; sanctions under `aml` in watch-sweeper
  v2 and library-confirmer v3; the console queue's New instrument and New obligation filters,
  the review screen's facts for a new record, and approving a page at once with one passkey,
  each proposal through its own approval (PRO-S16, PRO-S17).
- **Owner-blocked:** approving the queue (the agent that filed it cannot), publishing the two
  new agent versions, and Digitaliseringsministeriet's successor; listed in
  `docs/TODO_FOR_alex.md` ("The library baseline").

## Public registers (`main`, 2026-10-05, PRD 0.9, D-121, ADR 0066)

A bank's organisation and regulatory scope from GLEIF and Finansinspektionen's register, on
Alex's word ("go ahead, write the brief and build all steps"), built ahead of the rest of R3
(`docs/plans/briefs/PUBLIC_REGISTERS.md`; TEN-07, TEN-08, FP-05, AC-TEN2, AC-FP4, J-13).

- **Built (backend):** the registers adapter (live GLEIF and FI, mock for tests and E2E; the live
  one run against the real registers for SEB: 17 subsidiaries, 42 licences, 11 branches); the
  lookup job, its apply and the stored register facts (tenants 0006, TEN-S13); the nightly
  re-read (TEN-S14); the licence-to-term mapping (`register_terms.json`); company lines on the
  regulatory scope request with `entity_scope_exclusion` and their history (taxonomy 0013,
  FP-S21); the scope suggestions (FP-S20); the register's span honouring a company's
  exclusions (REG-S18); a total time limit on a lookup's and a re-read's register reads.
- **Built (screens):** "Fill in from public registers" on Organisation with the register facts on
  each legal entity, and "Suggested from your licences" on Regulatory scope with the company
  lines in the pending banner, the approve dialog and the history; J-13 inside the serial
  "operating markets" block (TEN-S13, FP-S20).
- **Left, deliberately:** the entity switcher and a membership's entity scope (D-96), markets
  from cross-border services, the Danish, Norwegian and Finnish licence registers, a Today
  row for a suggestion. Three questions with defaults are in `docs/TODO_FOR_alex.md`
  ("public-registers").

## One account in both zones (worktree branch, 2026-11-08, D-122, ADR 0067)

Alex's call of 2026-11-08: one account may be a bank's member and platform staff, with a
toggle between the two. It supersedes hardening H13's separate accounts.

- **Built (backend):** the refusals are gone (`bootstrap_platform` and its `--reenrol`, a bank
  invitation and its acceptance, a new bank's first administrator; the code
  `platform_account` no longer exists). `POST /me/context` switches behind a fresh step-up on
  the current session, revokes it (`context_switched`), writes the new session, rotates the
  refresh cookie and records a security-log sign-in and `session.context_switched`; `GET /me`
  lists `contexts`. Members carry `platformStaff`; `bootstrap_platform` audits a grant in each
  of the person's banks and `--reenrol` ends their bank sessions too (ID-S30, ID-S34 to S38).
- **Built (screens):** "Work in" in the account menu and the More sheet for a person with more
  than one place, running the passkey prompt and loading the new place's home; the "Platform
  staff" pill on Members (ID-S34, ID-S37 journeys; `dual@example-bank.test` in `seed_e2e`).
- **Left, deliberately:** no console screen to grant a platform role (the owner's shell stays
  the only door), and no remembered "last place" at sign-in: sign-in still lands in the oldest
  membership.
- **Built afterwards (2026-11-08, ID-S39):** a person who already holds a passkey joins a bank
  that invited them. Opening the link sends them no code (the same 202, `code_refused_enrolled`
  in the bank's log); `POST /me/invitations/accept` takes the token from a full session behind
  a step-up, refuses an unknown, closed, re-enrolment or someone else's token alike (410
  `invitation_expired`), and writes `invitation.accepted` and an `enrolled` row with the reason
  `invitation_accepted`; the same step-up then switches into the bank. On screen the code step
  offers "Already have a passkey? Sign in and join" to every visitor, the token waits in the
  tab's sessionStorage across sign-in, and a signed-in visitor gets "Join with your passkey"
  (`joiner@second-bank.test` in `seed_e2e`). Not done: the join panel does not name the bank before
  joining, since nothing tells the page which bank a token belongs to until it is accepted.
- **Built afterwards (2026-11-12, D-138):** every mail has an HTML part beside its unchanged
  plain text, from one layout (`apps/shared/mail_layout.py`, `design/system/mail.md`): the
  Letterhead direction Alex chose, with no picture and no remote font, every value escaped
  and every link held to the product (NFR-S20). All twelve mails use it: identity's five,
  the support request, the four reminders with the digest, and the weekly briefing. Not done:
  no Outlook was within reach, so the first look in a bank's mailbox is the owner's
  (`docs/TODO_FOR_alex.md`); identity's and the support request's mails are still English only.

## What applies, Licences and the law's own words (worktree branch, 2026-11-13, PRD 0.10, D-139 to D-143)

Alex's asks of 2026-11-12 and 2026-11-13: decide per company what its licences bring in,
with no limit on how many at once; see every company's licences under Admin; find a
regulation's obligations from its page; a shorter obligation page; and hold the law's own
words in the language the authority published them in, beside translations that say what
they are.

- **Built (register):** What applies (`/applies`) lists, per company, the obligations its
  licences leave in span with the answer so far (REG-S19, REG-S22). "Decide all" sets every
  unanswered one in one confirmed run, on the worker, each answer through the door of a
  single answer with its own audit event; a person's answers are never overwritten and a
  second run cannot start beside the first (REG-S20, D-140, AC-REG1b). The obligation page
  decides in one step, the reason suggested from the company's licence facts with no model
  (D-141).
- **Built (library):** a provision's original is the language of its instrument's
  jurisdiction, or the door refuses it; Finland's Swedish is the authority's own, and every
  other text beside an original is stored as a machine translation whatever the payload
  says. The obligation read and the provision tree give every language a text is held in
  (INV-S20, INV-S23, D-142, AC-INV3). The baseline gained `provisions/<tranche>.json`, its
  checker and its filing as `new_provision` proposals.
- **Built (screens):** Admin, Licences, one card per company with what each register line
  brings into scope (TEN-S16); the regulation page with its obligations by answer and, for
  a directive, its national laws (INV-S16, INV-S21); the obligation page as five cards, the
  rule's own words beside "In plain words", each text labelled original, official text or
  machine translation (INV-S22); the same three labels in the provision tree and both
  queues, and the kind "New provision" in the library queue's filter. Components are Radix
  and shadcn-pattern, coloured by the Green tokens (D-139).
- **Content:** 3,327 provisions in 24 files give 1,816 of the baseline's 1,894 obligations
  their text: Nordic statutes and supervisory regulations, EU acts, and the guidelines of
  EBA, ESMA and EIOPA. How each was read and checked:
  `docs/reviews/LAW_TEXT_REVIEW_2026-11-13.md`.
- **Reason drafted by AI (D-143, ADR 0069, answered 2026-11-13: licence facts only):** `POST /applicability/reason-draft` and "Draft with AI" in the dialog, purpose `reason_draft` (governance 0007), the draft's id carried with the answer so the AI log reads confirmed or edited; REG-S23 `@integration` green, `@e2e` fixme until run against the stack.
- **Left, deliberately:** a model rewording what the person typed (D-143's wider option);
  78 obligations whose text waits for a reason the file states. The corrections the reading
  of duty beside text proposes for 175 obligations are listed in
  `docs/reviews/law-text-2026-11-13/duty-reading.json` and nothing in the baseline's
  obligations was changed. `docs/TODO_FOR_alex.md` has what needs
  the owner.

## Every home market (cloud branch `claude/amazing-bohr-fbwf77`, 2026-11-14, PRD 0.12, D-145, ADR 0070)

Alex's ask of 2026-11-14: cover all of SEB's home markets, not only the Nordics and the EU,
throughout; keep the original legal text with English and Swedish beside it, translated
for meaning; and give the new markets everything the first ones have. SEB names twelve:
Sweden, Denmark, Norway, Finland, Estonia, Latvia, Lithuania, Germany, the United Kingdom,
the Netherlands, Austria and Switzerland.

- **Built (reference data):** eight more jurisdictions (`ee`, `lv`, `lt`, `de`, `gb`, `nl`,
  `at`, `ch`) and five more content languages (`et`, `lv`, `lt`, `de`, `nl`) in the
  reference seed; the six member states with the EU as parent, the United Kingdom and
  Switzerland with none, so a Union rule reaches ten countries and no longer "all"
  (FP-S12, I18N-S1). 71 authorities and 39 watched sources for the eight markets, each read
  on the body's own site or in an official directory
  (`docs/reviews/HOME_MARKETS_SOURCES_2026-11-14.md`).
- **Built (search):** German, Dutch and Lithuanian with PostgreSQL's own configurations,
  Estonian and Latvian word for word; search 0005 rebuilds the generated keyword column and
  its index. The mock embedder and both evaluation sets ask in all ten languages.
- **Built (library):** the baseline checker holds English and Swedish beside every
  national original, by jurisdiction, so a United Kingdom text carries Swedish; the door's
  cap on official languages is nine; the README has each new market's key format and what
  its legal database allows.
- **Built (agents):** the injection screen reads the five new languages (AGT-07), and a
  slow path in its older rules is closed: a page repeating one trigger word no longer
  stalls it (36 KB took ten seconds, 198 KB now takes 0.17). New
  versions of all six definitions name the markets: watch-sweeper 3, library-confirmer 5,
  tenant-source-watch 2, scope-researcher 2, library-baseline 3 and library-translator 2,
  which says to carry the meaning and never translate word for word. The eight national
  standards bodies are on `STANDARDS_PUBLISHER_HOSTS` (D-45).
- **Built (screens and copy):** nothing lists a market or a language from code, so the
  markets screen, the country filter, the agents' scope and the language pickers follow
  the rows. The organisation screen suggests a time zone per market; the public page lists
  the twelve markets with their sources; the published API's descriptions and the design
  cards name the thirteen jurisdictions and ten languages.
- **Content:** the statutes of seven of the eight markets, each fact read on the market's
  official legal database on 2026-11-14 and logged, each act with its duties in plain
  words and a plain summary: Germany (`de-acts`, 24 statutes, 169 duties, from
  gesetze-im-internet.de), the United Kingdom (`gb-acts`, 19 Acts, 84 duties, from
  legislation.gov.uk), Switzerland (`ch-acts`, 20 acts, 140 duties, from Fedlex), Latvia
  (`lv-acts`, 20 laws, 136 duties, from Likumi.lv), Austria (`at-acts`, 20 statutes, 133
  duties, from the RIS open-data interface), Estonia (`ee-acts`, 17 acts, 133 duties,
  from Riigi Teataja's interface) and the Netherlands (`nl-acts`, 15 statutes, 100
  duties, from the consolidated XML of the Basiswettenbestand, because wetten.overheid.nl
  closed every read). That is 135 statutes and 895 duties; the baseline now holds 679
  instruments and 2,789 obligations.
- **Regulations:** the United Kingdom's first (`gb-si`): 24 statutory instruments made by
  the Treasury or a Secretary of State, with 109 duties, among them the Money Laundering,
  Payment Services, Electronic Money and Payment Accounts Regulations, the ring-fencing
  and resolution orders, the tax reporting regulations, and eight sanctions regimes with
  their freeze, funds, licence and reporting duties. Then Germany's (`de-verordnungen`):
  26 regulations with 110 duties, 12 made by the Bundesministerium der Finanzen, 12 by
  BaFin and 2 by the Bundesregierung, among them SolvV, LiqV, GroMiKV, InstitutsVergV,
  AnzV, MaSanV, the Pfandbrief regulations, WpDVerOV, KAVerOV, DerivateV, PAngV and AWV.
  Then the Netherlands' (`nl-besluiten`): 25 decrees and regulations with 102 duties, 10
  royal decrees, 5 of the Minister of Finance, 7 of De Nederlandsche Bank and 3 of the
  AFM, among them the Bpr and Bgfo Wft, the Wwft's implementing decree and regulation,
  the rules on remuneration and mortgage credit, the CRS and FATCA decrees and De
  Nederlandsche Bank's Regeling toezicht Sanctiewet 1977. Then Switzerland's
  (`ch-verordnungen`): 30 ordinances with 127 duties, 21 of the Bundesrat (among them
  BankV, ERV, LiqV, FINIV, FIDLEV, FinfraV, KKV, GwV and DSV, and seven embargo ordinances
  with their freeze, funds and SECO reporting duties), 8 of FINMA and the SNB's NBV. Then
  Austria's (`at-verordnungen`): 26 regulations with 103 duties, 20 of the FMA (among them
  KI-RMV, CRR-BV 2021, KP-V 2025, VERA-V, the Online-IDV and the reporting regulations), 3
  of the Finance Minister (the account register and capital outflow regulations) and 3 of
  the Oesterreichische Nationalbank. No asset-freezing regulation under the SanktG 2024 is
  in the RIS. Then Latvia's (`lv-noteikumi`): 27 regulations with 131 duties, 10 of the
  Cabinet of Ministers (among them the AML reporting, sanctions, account register, CRS
  and FATCA, consumer credit and distance contract rules) and 17 of Latvijas Banka (internal
  control, credit risk with the debt-service and debt-to-income limits, customer due
  diligence, sanctions risk, outsourcing, remuneration, liquidity, suitability and
  complaints). No regulation of the former Financial and Capital Market Commission is
  still in force. Then Estonia's (`ee-maarused`): 30 regulations with 100 duties, 12 of
  Eesti Pank (the housing loan limits, the capital buffers, the reserve and the reports of
  credit institutions), 16 of the Minister of Finance (the FIU reports, collateral
  valuation, covered bond stress tests, the UCITS risk rules, the tax information
  declarations) and 2 Government sanctions, found through Riigi Teataja's own list of each
  act's implementing acts. Every one of the seven markets now holds its statutes and its
  regulations. The third tranches, the binding regulations the second ones found and left,
  began with Latvia's (`lv-noteikumi-2`): 29 regulations with 119 duties, 23 of Latvijas
  Banka (the capital adequacy assessment, credit risk capital, interest rate risk in the
  banking book, disclosure, fiduciary operations, the external audit of the internal
  control system, account switching, the internal control of payment institutions,
  binary options and CFDs, crypto-assets) and 6 of the Cabinet (DAC8, the account turnover
  report, the PEP check, confidential information, electronic orders, payment account fee
  information). Then Switzerland's (`ch-verordnungen-2`): 26 ordinances with 101 duties,
  4 of FINMA (MarV-FINMA, KreV-FINMA, HBEV-FINMA, AVO-FINMA) and 22 of the Bundesrat
  (FINMA-PV, TJPV, the cyber security ordinance, two asset-freeze ordinances under the
  SRVG and seventeen more embargo ordinances, each with its freeze, funds and reporting
  duties). Then Austria's (`at-verordnungen-2`): 19 regulations with 90 duties, 15 of the
  FMA (the consumer credit reporting, MiCA, covered bond, fund, Bausparkassen and derivative
  risk regulations among them), 3 of the Oesterreichische Nationalbank (AnaCredit, ZABIL,
  payment system security) and 1 of the Finance Minister. Then Estonia's
  (`ee-maarused-2`): 28 regulations with 82 duties, 12 of Eesti Pank (the systemic risk
  buffer, the balance of payments and off-balance-sheet reports, operational risk reports,
  accounts at Eesti Pank, payment orders, euro banknotes) and 16 of the Minister of Finance
  (e-money and payment institution rules, fund and credit provider reports, the covered
  bond register, nominee accounts, investor protection contributions, the depositor
  information sheet), with the Justice Minister's two credit information forms added once
  the ministry was seeded (30 regulations, 92 duties in all). Then Germany's
  (`de-verordnungen-2`): 20 regulations with 95 duties, and the justice and economy
  ministries' RechZahlV and VersVermV added once they were seeded (22 regulations, 107
  duties in all),
  13 of BaFin (the tied agents, refinancing register, voting rights, net short positions,
  investment firm notifications, owner control and remuneration, KAGB outsourcing,
  Bausparkassen and crypto-asset market regulations among them), 6 of the finance ministry
  and the Bundesregierung's restructuring fund regulation. Gesetze im Internet reset almost
  every connection from about 15:20 UTC, so only 10 of the 114 section pages the duties
  cite could be fetched again; the text of every cited section was compared with the
  regulation's XML and its full-text page instead. Then the Netherlands'
  (`nl-besluiten-2`): 25 regulations with 83 duties, among them thirteen Sanctieregelingen
  of the Minister of Foreign Affairs (terrorism, ISIS and Al Qaida, Ukraine, the Russian
  Federation, Belarus, Iran, Syria, Libya, North Korea, human rights), the Bmfo, Bptfg and
  Bm Wft, the bank data referral portal, the banker's oath and De Nederlandsche Bank's
  recognition of three other states' systemic risk buffers. Last, the United Kingdom's
  (`gb-si-2`): 29 instruments with 123 duties, 26 sanctions regimes under the Sanctions
  and Anti-Money Laundering Act 2018 (Belarus, Syria, Venezuela, Libya, Iraq, Myanmar,
  chemical weapons, cyber, irregular migration, Iran nuclear and sixteen more), each with
  its freeze, funds, licence and reporting duties, the MiFI Regulations' position limit
  duty, the cryptoasset reporting regulations and the Mortgage Credit Directive Order.
  Every one of the seven markets now holds three tranches: the baseline holds 1,044
  instruments and 4,266 obligations.
- **The law's own words:** the United Kingdom's first (`provisions/gb-acts.json`): 91
  sections and Schedule paragraphs from legislation.gov.uk, the revised text in force on
  2026-11-14 read at its dated address, each cut by script and read twice from two of the
  publisher's forms (XML and HTML, then Akoma Ntoso as a third reader), with a Swedish
  translation beside each, written for meaning and marked as a machine translation. 78 of
  the 84 duties carry their text; six do not, because the site prints two wordings of the
  unit and only its editors' notes say which applies, or the unit holds tables. Then the
  Netherlands' (`provisions/nl-acts.json`): 97 articles from the Basiswettenbestand's
  consolidated XML of the version in force on 2026-11-14, read by two separately written
  parsers and a third reader that cuts each article from the raw file, with English and
  Swedish beside each; all 100 duties carry their text. Then Switzerland's
  (`provisions/ch-acts.json`): 167 articles of the consolidation in force on 2026-11-14,
  read from Fedlex's Akoma Ntoso XML and HTML and a third time from its DOCX, the German
  text only, with English and Swedish beside each; all 140 duties carry their text. Then
  Latvia's (`provisions/lv-acts.json`): 118 sections of the version Likumi.lv marks in force
  on 2026-11-14, read from its desktop and mobile pages and a third time through its
  document route, with English and Swedish beside each; all 136 duties carry their text.
  Republication rests on the Latvian Copyright Law, 6. pants, which leaves laws and their
  official consolidated versions outside copyright. Then Estonia's
  (`provisions/ee-acts.json`): 137 sections of the versions in force on 2026-11-14, read
  from Riigi Teataja's XML and plain text and a third time from its printed PDF, with the
  gazette's amendment notes kept in place and English and Swedish beside each; all 133
  duties carry their text. Then Austria's (`provisions/at-acts.json`): 124 sections of the
  versions in force on 2026-11-14 (the 2026 consumer credit act in its adopted wording from
  20 November), read from the RIS open-data store's XML and HTML and a third time from its
  PDF, with English and Swedish beside each; all 133 duties carry their text.
  The regulations' law text began with Switzerland's ordinances
  (`provisions/ch-verordnungen.json`): 154 articles, with English and Swedish beside each,
  listed names of sanctioned entities kept as printed; 127 of 127 duties carry their text,
  one of them in part because the article it also cites holds a table. Then the
  Netherlands' decrees and regulations (`provisions/nl-besluiten.json`): 124 articles and
  annex points with English and Swedish beside each; 99 of 102 duties carry their text, and
  three do not, because the article holds a table or a formula published only as an
  image. Last of the statutes, Germany's (`provisions/de-acts.json`): 155 sections from
  Gesetze im Internet's XML and section pages, read a third time from the full-act pages,
  with English and Swedish beside each; all 169 duties carry their text, so every statute
  tranche of the seven markets now carries the law's own words. Then the United Kingdom's
  statutory instruments (`provisions/gb-si.json`): 135 provisions with Swedish beside each;
  106 of 109 duties carry their text, and three do not, because legislation.gov.uk holds
  the 2023 disclosable arrangements regulations only as made. And Austria's regulations
  (`provisions/at-verordnungen.json`): 88 sections with English and Swedish beside each;
  99 of 103 duties carry their text, and four do not, because FMA-PIV § 3 sets its rates
  out as a table and VERA-V § 6a publishes its formulas only as images. Then Latvia's
  regulations (`provisions/lv-noteikumi.json`): 450 numbered points with English and
  Swedish beside each; all 131 duties carry their text. Then Estonia's regulations
  (`provisions/ee-maarused.json`): 139 sections and 5 annex points with English and Swedish
  beside each; 98 of 100 duties carry their text, and two do not, because the housing loan
  limits regulation publishes its formulas only as pictures. Last, Germany's regulations
  (`provisions/de-verordnungen.json`): 142 sections with English and Swedish beside each;
  109 of 110 duties carry their text, and one does not, because SolvV § 37 publishes its
  formula only as an image. Every statute tranche and every second tranche of the seven
  markets now carries the law's own words. The baseline's
  tests filed and approved everything on the branch together (39 tests, 798 s).
- **The law's own words for the third tranches** (`provisions/<market>-...-2.json`), read
  and translated as the earlier files were: Switzerland 92 articles, Latvia 287 points,
  Austria 79 sections, the Netherlands 94 articles, Estonia 175 units, the United Kingdom
  201 provisions and Germany 130 sections. Every new market now holds 65 to 77
  instruments and 285 to 386 obligations, as deep as the Nordics (65 to 96 and 238 to
  383), with 3,184 provisions in all; the baseline holds 1,049 instruments, 4,290
  obligations and 6,511 provisions. The Swedish for a MiFID product's target market is
  "målgrupp" in every file and "målmarknad" for an insurance product.
- **Left, deliberately:** Lithuania, whose register refuses the build session; the
  supervisors' rules that live outside the legal database (the FCA Handbook, read only
  through its API once a person has signed up for it, and the PRA Rulebook, whose text
  needs a licence) and the supervisors' circulars; the interface in the five new languages
  (I18N-02, R3); French and Italian for Switzerland; Swedish beside EU texts; licence
  registers beyond Sweden's; a sentence splitter that knows German capitalisation.
- **Owner-blocked:** publishing the new agent versions in the console, the order of the
  markets' inventory, a person to open the Lithuanian sites, and the questions in
  `docs/TODO_FOR_alex.md` ("Every home market").

## The SEB edition (branch `claude/magical-goodall-g2kekl`, 2026-12-15, D-150 to D-157, ADRs 0071 to 0077)

The SEB edition is built on its own branch and never ships to `main`, so the chunk table
above does not move for it. `docs/seb/SPEC.md` section 15 holds the counts and the full
list of what is open; `docs/reviews/SEB_EDITION_REVIEW_2026-12-15.md` holds the review of
the edition, finding by finding. The words are those of "Definitions" above, read for
this branch: built means the code is on the branch, tested names the suite that proves
it, and verified means a person exercised it against a running server. No part of the
edition is verified in that sense: nothing has run in a GCP project, against SEB's
Entra ID tenant or on Agent Runtime. Counts are of 2026-12-15.

| Part | Built | Tested | Verified | Open |
|---|---|---|---|---|
| One organisation, the derived schema (D-150, ADR 0071) | Ten SQL migrations in `backend-dotnet/db/migrations/`; no `tenant_id`, no row-level security; the role guard at boot | The .NET suite applies the migrations to a fresh database for every run; `MigratorTests`, `PlatformTests` | No | The seeded `agent_version` rows name another provider's model |
| Entra ID sign-in, step-up and sessions (D-151, D-154, ADR 0072) | Code flow through the API, roles from app roles, the step-up popup, the organisation's session limits, one session for both kinds of role | `IdentityTests` (16 tests, ID-S42 to ID-S51), 8 `@seb` journeys against a stand-in for Entra ID | No | No real token has been checked. A session keeps the stored roles until the next sign-in, step-up or limit. A sign-in in place for an expired session is not built. The `step_up_event` row has no audit row |
| Machine principals and a person's token (D-152, ADR 0074) | Google and Entra ID tokens map to `machine_principal` rows; a person's token reads only | `AgentsTests`, `PlatformTests`, `ProposalsTests`; the `@seb` journey ACC-S1 | No | scope-researcher's principal needs `agent-runs:write` to log its model calls |
| The .NET API on the same contract (D-155, ADR 0075) | 16 modules; 264 operations on 220 paths | 410 tests, all passing; `ContractParityTests` against Django's contract with the differences named in `contract-parity.allow` | No | Not built: the retention purge (AUD-04), the SIEM stream (INT-03), every export but the case file, the dashboard (REP-01) |
| The source gateway (D-157, ADR 0077) | `POST /source-fetches`, the worker's fetcher, the address rule, the budget, the cache, the retention. A research request's address check goes through it | `SourceGatewayTests` (98 test cases) on a stub in place of the outside world | No | The fetcher ran once outside the app, from the build network: 46 of 54 registered source addresses gave a page with text, and EUR-Lex gave none (`docs/runbooks/SEB_SOURCE_CHECK.md`, O-23). The gateway has served no real page to an agent, and the proxy's behaviour is not observed |
| The agents (D-153, `agents-adk/`) | watch-sweeper, library-confirmer and scope-researcher on the Agent Development Kit; the translator and the baseline filing as jobs of the worker | 121 offline tests in `agents-adk/`; the translator and the baseline in the .NET suite | No | The newest definitions (v4, v6, v4) are drafts and must be released by the steps in `agents-adk/README.md`. No evaluation has run against Gemini. The model-call route takes no idempotency key. The app does not derive a proposal's flags from the fetched pages |
| The worker | The outbox with retry and backoff, the scheduled jobs, the system health routes, the evidence scan with ClamAV as a sidecar | `WorkerTests`, `ScannerTests`, `CasesTests`, `CollabTests` | No | No retention purge. A mail can go twice when the worker stops between the relay's answer and the saved row |
| Feedback (D-156, ADR 0076) | The module, "Send feedback" in the account menu, "My feedback", the triage screen | `FeedbackTests` (8 tests, FBK-S1 to FBK-S5), one `@seb` journey | No | Who holds `feedback.manage` at SEB |
| The frontend | Entra ID sign-in, the step-up popup, the organisation wording, the feedback screens; the multi-bank screens are gone; types generated from the .NET contract | 2,350 unit tests in 218 files; 10 `@seb` journeys (10 of the 154 applying `@e2e` scenarios) | No | The other journeys are being ported from the Django stack. No nonce in the content security policy. The wordmark and the Swedish copy wait for SEB |
| The infrastructure (D-153, ADR 0073, `infra/gcp/`) | Terraform for the network, the proxy, Cloud Run, Cloud SQL, storage, keys, audit logs, alerts and the agents' identities | 16 plan tests on mocked providers; the misconfiguration scan | No | Never applied. No second region, image signing, VPC Service Controls or customer key for the agents. `FORWARDED_TRUSTED_NETWORKS` and `smtp_relay_cidrs` wait for the first deploy |
| The checks and the deploy | The workflow "SEB edition" (.NET, Terraform, the scan, agents, dependency advisories, CodeQL, the frontend, the `@seb` journeys); a deploy by hand, by digest, of a commit that passed it; `scripts/prepush-seb.sh` | The workflow runs on a pull request that touches the edition's paths, and by hand | No | No deploy has run |
| The specs for the edition | The "SEB edition" column in every `app.md`, the two edition lines under scenarios, `backend/apps/feedback/app.md`, the coverage gate `requirements_coverage_seb.py` | The gate: 260 applying `@integration` scenarios, 170 with a .NET test and 90 allowed, 0 problems | No | The 90 allowed scenarios each need a test that carries the ID. The source gateway has no scenarios in `backend/apps/agents/app.md` yet |
