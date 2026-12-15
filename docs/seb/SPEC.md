# Compliance Watch, SEB edition: specification

| Version | Date | Change | Decided by |
|---|---|---|---|
| 1.0 | 2026-12-15 | First SEB edition spec. Compliance Watch serves SEB only, runs inside SEB's own Google Cloud environment, signs people in with Entra ID, runs its agents on Gemini Enterprise Agent Platform, stores data in PostgreSQL with pgvector, has a feedback button on every screen, and has a .NET 11 backend in place of Django | Alex, in chat, 2026-12-15 |
| 1.1 | 2026-12-15 | The source gateway: agents never reach the internet. They ask the app for a page, and the worker's fetcher, deterministic code with no model in it, is the only code that fetches one for them (sections 2, 3, 6, 7, 8 and 10; D-157, ADR 0077) | Alex, in chat, 2026-12-15 |

This spec amends `PRD.md` (0.12) for the SEB edition. Where the two disagree on the
SEB edition, this spec wins; everywhere else the PRD and `docs/DECISIONS.md` stay in
force. `PRD.md` row 0.13 records the change. The architecture with its diagrams is
`docs/seb/ARCHITECTURE.md`. The decisions are ADRs 0071 to 0077 and
`docs/DECISIONS.md` rows D-150 to D-157. Requirement IDs refer to the PRD unless this
spec defines them (FBK).

## 1. What the SEB edition is

The SEB edition keeps what Compliance Watch does: one obligations inventory kept
current, and every regulatory change carried from first sighting to signed-off
evidence across the EU and the twelve home markets, in the languages the sources are
published in. Research agents find and propose, people decide, and every decision is
logged.

What changes is who uses it and where it runs:

- **One organisation.** SEB is the only organisation. There is no tenant switch, no
  onboarding of other banks, no billing and no tenant exit. SEB's own library team
  (people with the platform roles `library_editor` and `platform_admin`) curates the
  library; its compliance people work the register and the cases.
- **Inside SEB's environment.** The app, the database, the files, the agents and the
  model calls run in a Google Cloud project that SEB owns, in an EU region. People
  reach the app only from SEB's network.
- **Entra ID sign-in.** People sign in with their SEB Entra ID account. There are no
  passwords, passkeys, emailed codes or invitations in the app. Entra ID app roles
  give the system roles.
- **Agents on Gemini Enterprise Agent Platform.** The research agents run on Agent
  Runtime, built with the Agent Development Kit, and use Gemini models through the EU
  endpoint.
- **.NET 11 backend.** One ASP.NET Core image runs the API, the worker and the
  migrations. The API contract (paths, fields, codes) stays, so the screens keep
  working.
- **Feedback.** Every screen has a feedback button for ideas, improvements and things
  that look wrong (section 9).

## 2. Invariants as amended

`CLAUDE.md` section 5 stays in force with these amendments, which Alex decided on
2026-12-15 by asking for a single-company edition with Entra ID sign-in:

| Invariant | SEB edition |
|---|---|
| Two zones, tenant tables under row-level security | Two zones stay as two kinds of data: the library of sourced public facts, which changes only through approved proposals, and SEB's own judgement and work. There is one organisation, so there is no `tenant_id` and no row-level security. The app's database role `cw_app` still owns nothing and cannot bypass a trigger; the app refuses to boot on a role that owns a table, is a superuser or has BYPASSRLS. Access is decided per route by permissions, and a test fails when a route has no gate (D-150, ADR 0071) |
| Proposals are the only door into the library | Unchanged. A database trigger still refuses every library write that does not come through an approved proposal or the re-verification stamp |
| Four eyes with a passkey step-up | Four eyes unchanged, enforced by the same check constraints. The step-up is a fresh Entra ID sign-in under a Conditional Access authentication context (`STEP_UP_AUTH_CONTEXT`, default `c1`), not older than `STEP_UP_FRESHNESS_MINUTES` (default 5). Each one is a row in `step_up_event`, and the audit row names it (D-151, ADR 0072). D-125 stays |
| No passwords, emailed code for enrolment only | No passwords. Entra ID is the only way in. The emailed code, enrolment and recovery are gone because Entra ID owns them (D-151) |
| Nothing overwritten, audit and outbox through `record()` | Unchanged. In .NET it is `Auditor.Record`, which refuses to run outside a transaction. The retention purge stays. Tenant exit is gone (there is no other bank) |
| AI output labelled, every model call logged | Unchanged. Model calls go to Gemini through Vertex AI in the EU multi-region endpoint, with the model named per call (D-153, ADR 0073) |
| Enums for kinds only, vocabularies are rows | Unchanged, and the feedback category and status are vocabularies |
| Six pill tones through `Pill` | Unchanged |
| Tenant content never reaches logs, analytics or an unapproved model | Unchanged; "tenant content" now reads "SEB's content". Logs go to Cloud Logging inside SEB's project. Sentry is gone |
| PostgreSQL with pgvector everywhere | Unchanged: Cloud SQL for PostgreSQL 16 with pgvector |
| Never lower a gate or mock an API in E2E | Unchanged. E2E signs in through a test OpenID Connect provider that plays Entra ID, through the UI (section 11) |
| Fetched content is untrusted | Unchanged, and stricter: agents never reach the internet. An agent asks the app for a page; the worker's fetcher is the only code that fetches a page for an agent, and it has no model in it. The agents' subnet reaches the load balancer and nothing else. The fetcher takes no instruction from a page: it checks the address against an allowlist, goes out only through the egress proxy, keeps the visible text and screens it before a model sees it (D-157, ADR 0077) |
| API keys reach no library row | There are no API keys. Agents and tools call with Google or Entra ID workload tokens that map to machine principals with scopes; no scope reaches a library row (D-152, ADR 0074) |

## 3. Architecture in short

`docs/seb/ARCHITECTURE.md` has the diagrams. In short:

- **Users** in SEB's network reach an internal Application Load Balancer. It sends
  `/api/*` to the `api` Cloud Run service and everything else to `web` (Next.js).
- **api** (ASP.NET Core, .NET 11) holds every rule. It is the backend for frontend for
  Entra ID: it runs the OpenID Connect code flow with PKCE, keeps the session on the
  server (`user_session`) and gives the browser one HttpOnly cookie,
  `__Host-cw-session`. It also accepts bearer tokens from agents (Google ID tokens)
  and from tools (Entra ID tokens).
- **worker** (the same image) dispatches the outbox and runs the scheduled jobs:
  agent schedules, reminders, the digest, the nightly register re-check and the
  retention purge. It replaces Celery and Redis. It also hosts the source fetcher:
  the one piece of code that fetches a regulator's page for an agent, through the
  egress proxy, with no model in it (section 8).
- **migrate** (the same image, a Cloud Run job) applies the SQL migrations in
  `backend-dotnet/db/migrations/` under an advisory lock.
- **Cloud SQL** for PostgreSQL 16 with pgvector, private IP only, IAM database
  authentication, CMEK, backups and point-in-time recovery.
- **Cloud Storage** for evidence and exports (CMEK), scanned by a ClamAV service
  before they are kept.
- **Agents** on Agent Runtime, one service account each, call the API with Google ID
  tokens and use Gemini through Vertex AI in the EU. They never reach the internet:
  their network reaches the load balancer and nothing else, and they ask the API for
  the pages they read (the source gateway, D-157).
- **Egress** is one Secure Web Proxy with host allowlists. Only the worker's subnet
  may ask it for a regulator's site; the API and the worker may ask it for the
  platform's own hosts (Entra ID, Google sign-in, the EU Gemini endpoint, ClamAV's
  signatures).
- **Vertex AI** serves Gemini for Ask, drafts and translations, and the embedding
  model for search.
- **Cloud KMS** holds the keys for the database, the bucket and the ASP.NET Core
  data-protection key ring. **Secret Manager** holds the Entra ID client secret only
  if workload identity federation is not used.
- **Entra ID** signs people in and holds their roles. The API signs in to Entra ID as
  itself without a secret through workload identity federation with its Google
  service account.

## 4. Identity and access

### 4.1 People

- **Sign-in.** `GET /api/v1/auth/sign-in?returnTo=<local path>` starts the Entra ID
  code flow with PKCE. Entra ID returns to `/api/v1/auth/callback`. The API checks
  the token's tenant (`tid` equals `ENTRA_TENANT_ID`), finds the person by object id
  (`oid`) or creates them on the first sign-in (just in time), sets their system
  roles from the token's app roles, writes a `login_event` and opens a session.
  `returnTo` must be a local path.
- **Roles from Entra ID.** Each system role row carries `entra_app_role`
  (`ComplianceWatch.<role key>`, for example `ComplianceWatch.compliance_officer`).
  At each sign-in the person's system roles become exactly the app roles in the
  token; each change writes an audit row with the actor "Entra ID". A person whose
  token holds no app role of the app is refused with 403 `no_access`. Custom roles
  and teams that an admin set in the app stay as the admin set them.
- **Sessions.** The session lives in `user_session` with an idle limit
  (`SESSION_IDLE_MINUTES`, default 30) and an absolute limit
  (`SESSION_ABSOLUTE_HOURS`, default 10). The cookie is HttpOnly, Secure, SameSite
  Lax and host-only. A person lists and ends their own sessions
  (`GET /api/v1/auth/sessions`, `DELETE /api/v1/auth/sessions/{id}`). Every request
  reloads the person and their permissions from the database, so a deactivated person
  or a removed role stops working at the next request. A write from a browser must
  come from the app's own origin (403 `origin_refused`).
- **Step-up.** A route that needs a step-up answers 403 `step_up_required` with
  `stepUpUrl` `/api/v1/auth/step-up`. The screen opens it in a popup; the API sends
  the person to Entra ID with `prompt=login`, `max_age=0` and a claims request for the
  authentication context; on return it checks `acrs` holds the context and
  `auth_time` is fresh, writes `step_up_event`, and the popup tells the screen to
  retry. SEB's Conditional Access policy for that context decides what the person
  does (for example phishing-resistant MFA).
- **Sign-out.** `POST /api/v1/auth/sign-out` ends the session and removes the cookie.

### 4.2 Machines

- **Agents** on Agent Runtime call with a Google ID token for the audience
  `MACHINE_AUDIENCE`. The API checks the signature, the audience and
  `email_verified`, and finds the `machine_principal` row with issuer `google` and
  the service account email as subject.
- **Integrations and SEB's own agents** (agent access, ACC) call with an Entra ID
  application token for the API's audience (`ENTRA_API_AUDIENCE`); the subject is the
  calling application's id.
- **A person's own token** from a tool (for example a developer's assistant) is an
  Entra ID delegated token for the API's scope. It acts as that person with their
  permissions, can only read, and can never step up. It replaces personal access
  tokens (ACC-03 as amended).
- A machine principal holds scopes (`agent-runs:write`, `sources:write`,
  `changes:write`, `proposals:write`, `proposals:review`, `library:read`,
  `search:read`, `tenant:read`, `upcoming:read`). An agent access principal holds
  read scopes only, and a check constraint holds the same rule. Registering or
  revoking a principal needs `agents.manage` or `agent_access.manage`, a step-up and
  an audit row. There is no key to show, hash, rotate or leak.

### 4.3 Requirements ID as amended

| ID | SEB edition |
|---|---|
| ID-01 | Changed: a person joins by their first Entra ID sign-in, with the roles SEB assigned in Entra ID. No invitations |
| ID-02, ID-03 | Replaced: Entra ID is the only way in; no code, no passkey, no password in the app |
| ID-04 | Changed: a person sees and ends their sessions. Credentials are Entra ID's |
| ID-05 | Removed: recovery is Entra ID's |
| ID-06 | Changed: step-up is a fresh Entra ID sign-in under the authentication context, recorded on the audit event |
| ID-07 | Replaced by SEB's Conditional Access policies |
| ID-08 | Kept: idle and absolute session limits as settings |
| ID-09 | Kept: permissions are code, roles are rows; system roles come from Entra ID app roles; the organisation always keeps one admin |
| ID-10 | Replaced: machine principals with scopes and workload tokens, revocable, with last use; no keys |
| ID-11 | Kept: the security log of sign-ins, refusals, role changes from Entra ID, step-ups and machine calls |
| ID-12 | Replaced: Entra ID is the identity provider; SCIM is not needed because sign-in provisions just in time and app roles are read at every sign-in. Deprovisioning: a person removed from the app's assignment in Entra ID can no longer sign in, and an admin deactivates them in the app; open sessions end at their idle limit (O-05) |
| ID-13 | Replaced: the internal load balancer and Conditional Access limit where people sign in from |

## 5. Permissions and roles

PRD section 6 stays, with these changes (D-154):

- The seven system roles are active again, each mapped to an Entra ID app role. The
  single-role mode of D-136 ends. Reader is the default role.
- Removed: `tokens.create`, `tenants.manage`, `support_access.grant`.
- New: `feedback.create` (every system role) and `feedback.manage` (admin).
- The platform roles `library_editor` and `platform_admin` are SEB's library team and
  are Entra ID app roles too (`ComplianceWatch.library_editor`,
  `ComplianceWatch.platform_admin`).

## 6. Data model

The schema is the Django schema, migrated and reduced to one organisation by
`backend-dotnet/db/tools/derive_baseline.py`, so every check constraint, trigger and
seed row carries over (ADR 0071). The migrations are plain SQL:

| Migration | What it holds |
|---|---|
| `0001_baseline.sql` | 155 tables with their constraints, indexes, triggers and functions, without tenants |
| `0002_reference_data.sql` | Vocabularies, roles, agents, authorities, jurisdictions, languages and the other reference rows |
| `0003_seb_edition.sql` | Entra ID object ids and app-role mapping, `user_session`, `step_up_event`, `machine_principal`, feedback and its two vocabularies, the organisation row, the role matrix, the data-protection key table |
| `01x0_*.sql` | Changes a module port needs, one range per module. `0160_source_fetch.sql` adds `source_fetch`, the source gateway's queue and cache |

Table disposition:

- **Renamed:** `tenant` to `organisation` (one row), `tenant_content_language` to
  `content_language`. `owner_tenant_id` on library-zone rows becomes `private`.
  `step_up_assertion_id` becomes `step_up_event_id`; `api_key_id` becomes
  `machine_principal_id`.
- **Removed:** `invitation`, `invitation_role`, `otp_code`, `webauthn_credential`,
  `auth_challenge`, `device_link`, `step_up_assertion`, `support_access`, `api_key`,
  `proposal_tenant`, the Django session table and `django_migrations`.
- **New:** `source_fetch` (D-157). It is working state, not a ledger: a row is
  claimed, filled in and read back, and whole rows are deleted after
  `FETCH_RETENTION_DAYS` (90). The audit rows of each fetch stay.
- **Kept with their names:** tables whose name says tenant (`tenant_role`,
  `tenant_obligation`, `tenant_agent` and others) keep it, because renaming them
  touches contracts, history and tests without helping anyone. In this edition
  "tenant" in an identifier means SEB.

## 7. API

- The contract stays: the same paths under `/api/v1` (the `/tenant/...` paths keep
  their names), methods, query parameters, camelCase fields, status codes, problem
  `code` values (RFC 9457), pages of `{items, total}` with limit and offset (default
  20, maximum 100) and `If-Match` with 409 `stale_write`. Request and response records
  keep the Django schema names and operation ids, so the generated TypeScript types
  keep theirs.
- Removed: the passkey, code, invitation, device-link and refresh routes under
  `/auth`, `/me/passkeys`, `/me/tokens`, `/me/invitations`, `/me/device-links`,
  `/me/context`, `/tenant/invitations`, `/tenant/members/{id}/reissue-enrolment`,
  `/tenant/api-keys`, `/agent-keys`, `/tenant/support-access`, `/console/tenants`,
  `/console/support-access`, billing and tenant exit, and `POST /tenant/members`
  (people come from Entra ID).
- New: `/auth/sign-in`, `/auth/callback`, `/auth/step-up`, `/auth/sign-out`,
  `/auth/sessions`, the machine principal routes of the Agents module,
  `/feedback` (section 9), and the source gateway's `POST /source-fetches` and
  `GET /source-fetches/{id}` for agents (section 8).
- `/me` returns `organisation` (`id`, `name`, `timezone`) where it returned the
  tenant, and no list of tenants.
- The OpenAPI document is served at `/api/v1/openapi.json` and exported in CI;
  `frontend/src/types/api.generated.ts` is generated from it.

## 8. Agents on Gemini Enterprise Agent Platform

- **Where they run.** Each agent definition SEB keeps is a Python package built with
  the Agent Development Kit and deployed to Agent Runtime in SEB's project
  (`agents-adk/`). Each runs as its own service account, so the proposer and the
  confirmer are different principals and four eyes holds (PRO-02).
- **Who starts them.** The .NET worker stays the scheduler of record (AGT-06). It
  opens a run, applies budgets and schedules, and starts the agent on Agent Runtime
  through `IAgentRunner`. The agent calls back into the agent API (AGT-01) with its
  Google ID token: source checks, changes, proposals and the run's close.
- **Which agents.** `watch-sweeper`, `library-confirmer`, `library-translator`,
  `library-baseline` and `scope-researcher` (D-149). `tenant-source-watch` stays
  retired.
- **Models.** Gemini through Vertex AI, through the EU multi-region endpoint so that
  machine-learning processing stays in the EU. The model is a setting
  (`GEMINI_MODEL`), which production requires, because which Gemini version the EU
  endpoint serves changes by model (O-03). D-148 (a model per agent) stays, with the
  models SEB allows on Vertex AI in the EU. The embedding model is
  `gemini-embedding-001` truncated to 1024 dimensions (`search_chunk.embedding` is
  `vector(1024)`); changing it re-indexes the library.
- **What they may reach.** The API and Vertex AI, and nothing else. An agent never
  reaches the internet (D-157, ADR 0077). Its `fetch` tool asks the source gateway:
  - `POST /source-fetches` with the run and the address, then
    `GET /source-fetches/{id}` until the fetch ends. Machine principals only, scope
    `library:read`, and only under the caller's own open run.
  - The API refuses an address before anything is queued: `https` only, no
    credentials, no port but 443, no literal IP address, and a host on
    `FETCH_ALLOWED_HOSTS` or a subdomain of one. An empty list refuses every fetch.
  - Each request counts against the definition version's `max_fetches_per_run`,
    under a lock on the run. Over it the answer is `fetch_budget_exhausted`, which
    the agent reads as data and which does not end the run.
  - The worker's fetcher gets the page: deterministic code, no model call, through
    the egress proxy only, GET only, each redirect hop checked again, with a time
    limit and a size limit. It keeps the visible text, drops scripts, comments and
    hidden elements, reads a PDF as text, and screens the result for instructions
    aimed at a model before any model sees it (AGT-07).
  - A page fetched less than `FETCH_CACHE_MINUTES` (15) ago answers without going
    out. Each request and each outcome has an audit row that names the address and
    never the page's text.
  - Agents stay inside the sector scope (AGT-08): the allowlist holds regulators'
    and legislators' hosts only, and a blocked page is a refused fetch that nothing
    works around.
- **Budgets.** The monthly budget per agent stays (D-147), counted from the logged
  model calls.

## 9. Feedback (new group FBK)

The people who use Compliance Watch tell the product team what they want and what
looks wrong, without leaving the screen they are on.
The app spec with the scenarios in full is `backend/apps/feedback/app.md`.

### 9.1 Requirements

| ID | Requirement | P | R |
|---|---|---|---|
| FBK-01 | Every signed-in screen has a feedback button. It opens a dialog to send an idea, an improvement or something that looks wrong: a category, a title (1 to 200 characters) and a description (1 to 5000). The app adds the page's path (without query or fragment), the app version and the browser. No screenshots | M | SEB 1 |
| FBK-02 | A person sees what they sent, its status and the team's answer, on "My feedback", and is notified when the status or the answer changes | M | SEB 1 |
| FBK-03 | A person holding `feedback.manage` lists all feedback, filters it by status, category and open or closed, and sets the status and an answer. A closed status needs an answer. Concurrent changes are refused (`If-Match`) | M | SEB 1 |
| FBK-04 | Categories and statuses are vocabularies (`feedback_category`: idea, improvement, bug; `feedback_status`: new, under review, planned of kind open, done and declined of kind closed) that an admin extends. Feedback text never reaches a log, analytics or a model; the audit row names the feedback and its category only. A person sends at most `FEEDBACK_PER_HOUR` (default 20) in an hour | M | SEB 1 |

### 9.2 Acceptance criteria

- **AC-FBK1.** Sending stores the feedback with status `new`, writes one audit row
  without the person's text, and answers 201 with the record.
- **AC-FBK2.** A person reads their own feedback; another person without
  `feedback.manage` gets 404 for it.
- **AC-FBK3.** A change with an old version gets 409 `stale_write`; closing without an
  answer gets 422; the sender gets a notification after a status or answer change.

### 9.3 Scenarios

- **FBK-S1, anyone sends feedback and the audit row holds no text they wrote**
  `@integration` `@e2e` (FBK-01, FBK-04, AC-FBK1)
- **FBK-S2, the sender sees their own and nobody else's** `@integration` `@e2e`
  (FBK-02, AC-FBK2)
- **FBK-S3, the product team answers and a stale version is refused** `@integration`
  `@e2e` (FBK-03, AC-FBK3)
- **FBK-S4, an unknown category and an empty title are refused and store nothing**
  `@integration` (FBK-01, FBK-04)
- **FBK-S5, a person sends at most FEEDBACK_PER_HOUR in an hour** `@integration`
  (FBK-04)

## 10. Hosting, operations and non-functional requirements

| ID | SEB edition |
|---|---|
| NFR-01 | Replaced: one organisation; every route has a permission, scope or named reason to be open, proven by a test over all routes; the database role separation stays |
| NFR-02 | Kept: API under 250 ms server time (`Server-Timing: app`, a warning above `API_BUDGET_MS`), screens under 500 ms, hybrid search under 800 ms, Ask's first token under 2 s |
| NFR-03 | Kept |
| NFR-04 | Changed: SEB's own Google Cloud project in an EU region (europe-north1 by default, europe-north2 possible), internal ingress only, CMEK on the database, files and key ring, Vertex AI through the EU endpoint. The assurance pack becomes SEB's internal security review (O-07) |
| NFR-05 | Removed: no billing |

Operations:

- **Deploy.** GitHub Actions builds the two images and pushes them to Artifact
  Registry with Workload Identity Federation (no service account keys), runs the
  `migrate` job, then deploys `api`, `worker` and `web`. Deploys start by hand
  (O-08). Railway stays for the multi-bank product and is not used by this edition.
- **Logs and errors.** JSON logs to Cloud Logging with the request id; errors to
  Error Reporting. A log holds a person's name and id at most, and of a fetched page
  the host and the outcome at most.
- **Egress allowlist.** One Terraform variable, `regulator_hosts`, feeds the app's
  `FETCH_ALLOWED_HOSTS` and the proxy's URL list. The proxy matches a listed host
  exactly; the app also accepts its subdomains, so a subdomain has to be listed to
  get through. The fetch limits are settings with bounds checked at boot:
  `FETCH_MAX_BYTES`, `FETCH_MAX_CHARS`, `FETCH_TIMEOUT_SECONDS`,
  `FETCH_PARSE_SECONDS`, `FETCH_MAX_REDIRECTS`, `FETCH_MAX_LINKS`,
  `FETCH_CACHE_MINUTES`, `FETCH_RETENTION_DAYS`, `FETCH_STUCK_MINUTES` and
  `FETCH_CONCURRENCY`.
- **Mail.** An SMTP relay inside SEB (`SMTP_HOST`) sends notifications and the
  digest.
- **Calendar feed.** Outlook cannot reach an internal-only address, so the roadmap
  calendar is a download of the `.ics` file rather than a subscription (HOM-04 as
  amended) unless SEB publishes the feed through its own gateway (O-06).
- **Backups.** Cloud SQL automated backups and point-in-time recovery; the bucket has
  object versioning.

## 11. Requirement disposition

Everything not listed here is kept as the PRD states it, read with "the bank" as SEB.

| Group | SEB edition |
|---|---|
| ID | Section 4.3 |
| TEN | TEN-01 kept as the organisation's profile. TEN-02, TEN-03, TEN-04, TEN-05 kept. TEN-06 removed (no vendor support access). TEN-07, TEN-08 kept; GLEIF and Finansinspektionen are on the egress allowlist |
| VOC, FP, INV, PRO, WAT, REG, CAS, SRC, HOM, COL | Kept. WAT-06 kept as SEB's own sources. HOM-04 calendar feed as section 10 says. COL-02 also notifies a feedback sender (FBK-02) |
| AGT | Kept, on Agent Platform (section 8). AGT-03 and AGT-04 apply to SEB's library team and SEB's own agents alike |
| ACC | Kept, except ACC-03: credentials are machine principals and a person's own Entra ID token (section 4.2). ACC-08 tenant reach stays as SEB's switch for letting its own agents read the register |
| OWN | Kept: SEB's private records stay private, never indexed and never a model input |
| REP, INT | Kept. REP-04 tenant export and exit removed; a full export for SEB's own archive stays. INT-03 sends the audit stream to SEB's SIEM |
| AUD | Kept |
| ADM | ADM-01 kept without invitations, passkey re-enrolment and billing. ADM-02 kept without tenants, plans and support access |
| I18N | Kept |
| NFR | Section 10 |
| FBK | New, section 9 |

## 12. Migration and cut-over

1. The .NET backend is built beside Django in `backend-dotnet/`, module by module, on
   the same API contract, each module with its tests (`backend-dotnet/PORTING.md`).
2. The frontend moves to Entra ID sign-in, the step-up popup, the feedback button and
   the organisation wording, and drops the multi-bank screens.
3. The GCP infrastructure (`infra/gcp/`) and the agents (`agents-adk/`) are built and
   applied to SEB's test project.
4. The E2E journeys run against the .NET backend, a production Next build and a test
   OpenID Connect provider that plays Entra ID, with a .NET seed:
   `npm run test:e2e -- --grep @seb` in `frontend/` (`tests/e2e/support/start-backend-seb.sh`,
   the `seed-e2e` command in `backend-dotnet/src/ComplianceWatch.Api/Seed/`). Docker runs the
   provider; `ENTRA_AUTHORITY` points the API at it and is refused without `E2E_MODE` and in
   production.
5. Data: SEB starts from the reference data and the library baseline the agents file.
   The image carries the baseline (`backend/apps/library/baseline`). The command
   `file-library-baseline`, run as the Cloud Run job of that name (`infra/gcp/README.md`),
   files it as proposals of `library-baseline`, exactly as Django's `file_library_baseline`
   does. People approve them, and a rerun files what those approvals made due. Unlike
   Django, no schedule refiles it and an approval does not queue the next filing: a person
   reruns the job.
   If SEB has used the multi-bank product, a one-off export of its tenant zone and the
   library is loaded by a migration script (O-09).
6. When the .NET backend passes the whole suite, the Django backend is removed from
   this edition.

## 13. Open questions for SEB and Alex

| ID | Question | Default until answered |
|---|---|---|
| O-01 | Which GCP project, region and network SEB gives the app, and how its network reaches the internal load balancer (Interconnect, VPN, Private Service Connect) | europe-north1, a new VPC, internal Application Load Balancer |
| O-02 | The Entra ID tenant, the app registration and who assigns the app roles | Section 4.1, `infra/gcp/ENTRA.md` |
| O-03 | Which Gemini model the EU endpoint serves that SEB approves, per use (Ask, drafts, translation, agents) | Production refuses to start without `GEMINI_MODEL` |
| O-04 | The Conditional Access policy behind the step-up authentication context | Context `c1`, phishing-resistant MFA |
| O-05 | Whether a person removed in Entra ID must lose open sessions at once (needs a Graph lookup or an event) | Ends at the idle limit; an admin can deactivate at once |
| O-06 | Whether SEB publishes the calendar feed through a gateway Outlook can reach | `.ics` download |
| O-07 | Which SEB security review replaces the assurance pack | The assurance pack's content as input |
| O-08 | Whether deploys to production need an approval in GitHub environments | Manual dispatch only |
| O-09 | Whether data from the multi-bank product moves to the SEB edition | Start from reference data |
| O-10 | Which regulator and register sites the egress allowlist holds at go-live | Terraform's `regulator_hosts`: every host the library baseline's registered sources name. The app's own register calls (GLEIF, Finansinspektionen) are not on a proxy list yet |
| O-11 | Which region hosts the agents, since Agent Runtime is not offered in europe-north1 or europe-north2 | `agent_region = europe-west4` |
| O-12 | Whether the Entra app signs in with a federated credential or a client secret | Federated credential, no secret |
| O-13 | The internal host name, its certificate from SEB's CA and the DNS records SEB's clients use | Variables `app_host` and `certificate_manager_certificate` |
| O-14 | The SMTP relay host for the briefing and notifications | Variable `smtp_host` |
| O-15 | One GCP project per environment, the Terraform state bucket and the reviewers of the `gcp-production` GitHub environment | `infra/gcp/README.md` |
| O-16 | Whether the migrator keeps a password or moves to IAM, which means changing the triggers' `session_user` check | Password in Secret Manager |
| O-17 | Whether ClamAV may run as a sidecar of the worker, since Cloud Run services take no raw TCP | Sidecar |
| O-18 | Customer-managed keys for the agents, which Agent Runtime supports only with a key in the agent's region | Not set; sessions in memory, telemetry off |

## 14. Verified facts this spec relies on

The sources and dates are in `docs/plans/Verification_Log.md` (entries of
2026-12-15). In short: .NET 11 is generally available (11.0.1 current); Entra ID
step-up uses a Conditional Access authentication context read from the `acrs` claim
and requested with a claims challenge; Entra ID accepts a federated credential from
Google with the audience `api://AzureADTokenExchange`; Cloud SQL for PostgreSQL
supports pgvector, private connectivity and IAM database authentication; Vertex AI
has an EU multi-region endpoint for Gemini whose model list changes by model;
Gemini Enterprise Agent Platform (formerly Vertex AI) offers Agent Runtime and the
Agent Development Kit; `gemini-embedding-001` returns 3072 dimensions by default and
truncates to a smaller `output_dimensionality`.

## 15. State of the build (2026-12-15)

The .NET API in `backend-dotnet/` serves 260 operations. Every module of the Django app is
ported, and `ContractParityTests` holds the published contract to Django's `/openapi.json`
except for the differences `backend-dotnet/contract-parity.allow` names with a reason. The
frontend's types are generated from the .NET contract (`generate-types-seb.sh`).

Gates that pass on this branch:

- `dotnet build` with warnings as errors, and `dotnet test`: 319 tests against PostgreSQL
  with pgvector. 96 of them are the source gateway's (`SourceGatewayTests`), with a stub in
  place of the outside world.
- Frontend: lint, typecheck, 2,315 unit tests with the coverage floors, the message and
  copy checks, and a production build.
- The `@seb` journeys, each titled by the scenario it proves (ID-S42, ID-S43, ID-S45, ID-S46,
  ID-S49, ACC-S1, and FBK-S1 to FBK-S3 in one journey), against the real .NET API, a stand-in
  Entra ID server and a production Next build: `npm run test:e2e -- --grep @seb`.
- Terraform `fmt`, `validate` and the mocked plan test, which also holds that the agents'
  subnet reaches only the load balancer and that only the worker's subnet reaches a
  regulator's site; the agents' 29 offline tests.

Not yet done or not yet proven:

- Nothing has run in a real GCP project or against SEB's Entra ID tenant (section 13).
- The Django-stack journeys that use passkeys, invitations, keys or the tenant console are
  not ported to the SEB stack; the `@seb` journeys cover sign-in, step-up, feedback and
  agent identities only.
- The source gateway has fetched no real page: its tests use a stub transport, and the
  proxy's behaviour (it resolves the name, it matches a listed host exactly) is read from
  Google's documentation, not observed.
- The app's two older outside calls of its own, the nightly register re-check and the
  address check of a research request, do not go through the source fetcher (D-157).
- No reranker; Ask's log rows carry no token counts; rate limits count per process; a
  retried job can send a mail twice; the live register readers ran only against their
  stand-in.
- Some first reads in the journeys exceed the 250 ms budget on a cold process.
