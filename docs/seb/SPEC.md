# Compliance Watch, SEB edition: specification

| Version | Date | Change | Decided by |
|---|---|---|---|
| 1.0 | 2026-12-15 | First SEB edition spec. Compliance Watch serves SEB only, runs inside SEB's own Google Cloud environment, signs people in with Entra ID, runs its agents on Gemini Enterprise Agent Platform, stores data in PostgreSQL with pgvector, has a feedback button on every screen, and has a .NET 11 backend in place of Django | Alex, in chat, 2026-12-15 |
| 1.1 | 2026-12-15 | The source gateway: agents never reach the internet. They ask the app for a page, and the worker's fetcher, deterministic code with no model in it, is the only code that fetches one for them (sections 2, 3, 6, 7, 8 and 10; D-157, ADR 0077) | Alex, in chat, 2026-12-15 |
| 1.3 | 2026-12-15 | The source check. A developer command runs the worker's own fetcher for one address, a fetch that meets a browser challenge ends as `failed` with `bot_challenge`, and the first check of the registered sources is on record (sections 8, 13 and 15; `docs/runbooks/SEB_SOURCE_CHECK.md`). New: question O-23 | The measurement of 2026-12-15. The decision on EU law is Alex's (O-23) |
| 1.4 | 2026-12-15 | The app checks an agent's writes against its own record, and a second security pass. The log of a model call is idempotent and holds failed calls; the app adds the gateway's risk flags to what an agent files; an agent the organisation runs itself never holds the library team's scopes; a form from a caller nobody knows is refused before it is read; the source gateway has scenarios of its own, AGT-S20 to AGT-S28 (sections 4.2, 6, 7, 8 and 15) | The second review passes of 2026-12-15 (`docs/reviews/SEB_EDITION_REVIEW_2026-12-15.md`) |
| 1.5 | 2026-12-16 | The edition's use cases in Use-Case 3.0 form, each step naming the requirements it serves (`docs/seb/use-cases/`, ADR 0078, D-158); the browser journeys ported to the .NET stack; section 15 counted again from a run of every gate | Alex, in chat, 2026-12-16 (use cases); the journey port and the gates |
| 1.6 | 2026-12-17 | Sign-in moves to the web server, decided and not built: the Node.js web server runs the Entra ID code flow and keeps the session, and the API only checks the person's token against Entra ID's signing keys. SEB's token is a placeholder until SEB names its format and claims (sections 4.1 and 13, O-24; D-159, ADR 0079) | Alex, in chat, 2026-12-16 and 2026-12-17 |
| 1.2 | 2026-12-15 | Corrections after the review of the edition (`docs/reviews/SEB_EDITION_REVIEW_2026-12-15.md`), so that the spec states what the code does. Changed: how sign-in names a person and what happens when Entra ID holds no role for them, the organisation's own session limits, and one session for both kinds of role (4.1); what a person's bearer token may do, the audiences, who registers a principal, the body limit and the forwarded headers (4.2); the migrations and the columns that kept their names (6); the new operations (7); which agents run where, how a run starts, logs its model calls and is limited, and how an agent is released (8); the feedback rows as the PRD now has them (9); alerts, audit logs, probes, mail, the calendar feed and the deploy by digest (10); the registers' own proxy list and the parts not built (11, 12, 13); the counts of section 15, each taken from a tool, and the full list of what is not done. New: the reading rule below and questions O-19 to O-22 | The review of 2026-12-15. The decisions it leaves to Alex and SEB are in `docs/TODO_FOR_alex.md` |

This spec amends `PRD.md` (0.12) for the SEB edition. Where the two disagree on the
SEB edition, this spec wins; everywhere else the PRD and `docs/DECISIONS.md` stay in
force. `PRD.md` row 0.13 records the change. The architecture with its diagrams is
`docs/seb/ARCHITECTURE.md`. The decisions are ADRs 0071 to 0079 and
`docs/DECISIONS.md` rows D-150 to D-159. Requirement IDs refer to the PRD unless this
spec defines them (FBK).

The PRD and each `app.md` were written for a product that several banks share, so read
their words for this edition as follows. "bleqq", "the platform", "platform staff" and
"outside the bank" mean SEB's library team, the people who hold the role
`library_editor` or `platform_admin`; no vendor and no other company takes part. "The
console" means the library team's screens, which are part of the same app. "The bank"
and "the tenant" mean SEB. One session holds every permission of its person, from the
organisation's roles and from the library team's roles together, and there is no switch
between the two (section 4.1; ADR 0072 amends ADR 0067 and D-122 for this edition).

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
| Nothing overwritten, audit and outbox through `record()` | Unchanged. In .NET it is `Auditor.Record`, which refuses to run outside a transaction. The retention purge (AUD-04) stays a requirement and is not built in .NET yet (section 15). Tenant exit is gone (there is no other bank) |
| AI output labelled, every model call logged | Unchanged. Model calls go to Gemini through Vertex AI in the EU multi-region endpoint, with the model named per call (D-153, ADR 0073). An agent on Agent Runtime logs each of its model calls through the API and stops when the app refuses the log row (section 8) |
| Enums for kinds only, vocabularies are rows | Unchanged, and the feedback category and status are vocabularies |
| Six pill tones through `Pill` | Unchanged |
| Tenant content never reaches logs, analytics or an unapproved model | Unchanged; "tenant content" now reads "SEB's content". Logs go to Cloud Logging inside SEB's project. Sentry is gone |
| PostgreSQL with pgvector everywhere | Unchanged: Cloud SQL for PostgreSQL 16 with pgvector |
| Never lower a gate or mock an API in E2E | Unchanged. E2E signs in through a test OpenID Connect provider that plays Entra ID, through the UI (section 12) |
| Fetched content is untrusted | Unchanged, and stricter: agents never reach the internet. An agent asks the app for a page; the worker's fetcher is the only code that fetches a page for an agent, and it has no model in it. The agents' subnet reaches the load balancer and nothing else. The fetcher takes no instruction from a page: it checks the address against an allowlist, goes out only through the egress proxy, keeps the visible text and screens it before a model sees it (D-157, ADR 0077). The API fetches nothing itself: the address of a "check this address" request must pass the gateway's rule before a run opens, and the agent asks the gateway for the page under that run. The worker's register lookups about SEB's own companies are the app's only other outside reads; they leave through the same proxy, on a host list of their own |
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
  the agent schedules and the launcher, reminders, the digest and the briefing, the
  library translator and the baseline filing, the nightly register re-check, and the
  deletion of expired exports and of old source fetches. The retention purge (AUD-04)
  is not among them yet (section 15). It replaces Celery and Redis. It also hosts the
  source fetcher: the one piece of code that fetches a regulator's page for an agent,
  through the egress proxy, with no model in it (section 8). It scans each evidence
  file with ClamAV, which runs as a sidecar container of the worker, and it does the
  register lookups (GLEIF, Finansinspektionen and the EBA register) through the egress
  proxy.
- **migrate** (the same image, a Cloud Run job) applies the SQL migrations in
  `backend-dotnet/db/migrations/` under an advisory lock.
- **Cloud SQL** for PostgreSQL 16 with pgvector, private IP only, CMEK, backups and
  point-in-time recovery. The API and the worker sign in with IAM database
  authentication. The migrator `cw_migrator` signs in with a password, because the
  triggers check `session_user` (O-16).
- **Cloud Storage** for evidence and exports (CMEK). The API stores an uploaded file
  as pending. The worker scans it, and only a clean file downloads or counts as
  evidence; the worker deletes the bytes of an infected one.
- **Agents** on Agent Runtime, one service account each, call the API with Google ID
  tokens and use Gemini through Vertex AI in the EU. They never reach the internet:
  their network reaches the load balancer and nothing else, and they ask the API for
  the pages they read (the source gateway, D-157).
- **Egress** is one Secure Web Proxy with host allowlists, and the proxy's own Cloud
  NAT, which nothing else uses, is the only way out. Only the worker's subnet may ask
  it for a regulator's site (`regulator_hosts`) or for a register about SEB's own
  companies (`register_hosts`, a list of its own that the source gateway's allowlist
  does not hold). The API and the worker may ask it for the platform's own hosts
  (Entra ID, Google sign-in, the EU Gemini endpoint, ClamAV's signatures). A firewall
  lets the two Cloud Run subnets reach the proxy, the database and, for the worker,
  the mail relay's ranges, and denies them every other private address.
- **Vertex AI** serves Gemini for Ask, drafts and translations, and the embedding
  model for search.
- **Cloud KMS** holds the keys for the database, the buckets, the image registry, the
  secrets, the audit log bucket, the agents' staging bucket and the ASP.NET Core
  data-protection key ring. **Secret Manager** holds the migrator's connection string,
  and the Entra ID client secret only if workload identity federation is not used.
  Cloud Run reads each secret at a version that Terraform names, never `latest`.
- **Entra ID** signs people in and holds their roles. The API signs in to Entra ID as
  itself without a secret through workload identity federation with its Google
  service account.

## 4. Identity and access

### 4.1 People

**Decided, not built (D-159, ADR 0079).** Sign-in moves from the API to the web server.
The Node.js web server will run the code flow and keep the session, and the API will
check the person's token on each call against Entra ID's signing keys and keep no session
for people. The rules below for finding a person, roles and step-up stay. Until that is
built, this section describes the API as the backend for frontend, as the code does. The
format and claims of SEB's token are a placeholder (O-24).

- **Sign-in.** `GET /api/v1/auth/sign-in?returnTo=<local path>` starts the Entra ID
  code flow with PKCE. Entra ID returns to `/api/v1/auth/callback`. The API checks
  the token's tenant (`tid` equals `ENTRA_TENANT_ID`), finds the person by object id
  (`oid`) and by nothing else, or creates them on the first sign-in (just in time),
  sets their system roles from the token's app roles, writes a `login_event` and opens
  a session. A token without an object id or without an address (`email`, or else
  `preferred_username`) is refused. An address that another person's row already holds
  is never linked to the new object id: the sign-in is refused, so a person whose
  Entra ID account was made again cannot sign in, and no screen repairs that yet
  (section 15). `returnTo` must be a local path. A refused sign-in sends the browser
  to `/sign-in?error=signin_failed` or `/sign-in?error=no_access`, never to an error
  body.
- **Roles from Entra ID.** Each system role row carries `entra_app_role`
  (`ComplianceWatch.<role key>`, for example `ComplianceWatch.compliance_officer`).
  At each sign-in the person's system roles become exactly the app roles in the
  token; each change writes an audit row with the actor "Entra ID". When the token
  holds no app role of the app, the API deletes the person's Entra-mapped roles, ends
  every open session of theirs, writes the audit rows and sends the browser to
  `/sign-in?error=no_access`. A deactivated person or membership gets the same answer.
  Custom roles and teams that an admin set in the app stay as the admin set them.
  Nobody changes their own roles or the permissions of a role they hold (422
  `own_roles`). A change in the app that leaves no active member with
  `members.manage` is refused (409 `last_admin`); a sign-in that takes the role from
  the last such member is not refused (section 15).
- **One session, both kinds of role.** A session holds every permission of its person:
  those of their organisation roles and those of their library team roles. The
  multi-bank product kept the two apart, one per session, with a switch behind a
  passkey (ADR 0067, D-122); this edition has no switch, and ADR 0072 says why.
- **Sessions.** The session lives in `user_session` with an idle limit
  (`SESSION_IDLE_MINUTES`, default 30) and an absolute limit
  (`SESSION_ABSOLUTE_HOURS`, default 10). An admin may set the organisation's own two
  limits in the security policy, and they then replace the defaults: the idle limit
  between `SESSION_IDLE_MINUTES_MIN` (15) and `SESSION_IDLE_MINUTES_MAX` (480), the
  absolute limit at most `SESSION_ABSOLUTE_HOURS_MAX` (24). The cookie is HttpOnly,
  Secure, SameSite Lax and host-only. A person lists and ends their own sessions
  (`GET /api/v1/auth/sessions`, `DELETE /api/v1/auth/sessions/{id}`). Every request
  reloads the person and their permissions from the database, so a deactivated person
  or a role removed in the app stops working at the next request. A role removed in
  Entra ID stops at the person's next sign-in or step-up; until then an open session
  keeps the stored roles, for the idle or the absolute limit at most (O-05). A write
  from a browser must come from the app's own origin (403 `origin_refused`).
- **Step-up.** A route that needs a step-up answers 403 `step_up_required` with
  `stepUpUrl` `/api/v1/auth/step-up`. The screen opens it in a popup; the API sends
  the person to Entra ID with `prompt=login`, `max_age=0` and a claims request for the
  authentication context; on return it checks `acrs` holds the context and
  `auth_time` is fresh, sets the person's roles from the token again, writes
  `step_up_event`, and the popup tells the screen to retry. A step-up whose token
  names no app role ends everything as a sign-in does and returns
  `/step-up-done?error=no_access`; a step-up that Entra ID refuses returns
  `/step-up-done?error=step_up_failed`. An audit row names a step-up only when the
  route's gate proved it fresh for that request. SEB's Conditional Access policy for
  that context decides what the person does (for example phishing-resistant MFA).
- **Sign-out.** `POST /api/v1/auth/sign-out` ends the session and removes the cookie.

### 4.2 Machines

- **Agents** on Agent Runtime call with a Google ID token for the audience
  `MACHINE_AUDIENCE`. The API checks the signature, the audience and
  `email_verified`, and finds the `machine_principal` row with issuer `google` and
  the service account email as subject.
- **Integrations and SEB's own agents** (agent access, ACC) call with an Entra ID
  application token for the API's audience; the subject is the calling application's
  id (`azp`, or else `appid`). The API accepts `ENTRA_API_AUDIENCE` and, when that has
  the form `api://<id>`, the id inside it. The sign-in client's id alone is not an
  audience. A bearer token from an issuer the API is not set up for names nobody (401).
- **A person's own token** from a tool (for example a developer's assistant) is an
  Entra ID delegated token for the API's scope, known by its `scp` claim. It acts as
  that person with their permissions, counts an Entra-mapped role only while the
  token's `roles` claim names it, and is refused when the claim names no role of the
  app. It can only read: every method but GET and HEAD answers 403
  `read_only_credential`. It can never step up. It replaces personal access tokens
  (ACC-03 as amended).
- A machine principal holds scopes (`agent-runs:write`, `sources:write`,
  `changes:write`, `proposals:write`, `proposals:review`, `library:read`,
  `search:read`, `tenant:read`, `upcoming:read`). An agent access principal holds
  read scopes only, and a check constraint holds the same rule. Registering or
  revoking an agent's principal needs `agents.manage` and a step-up, and for an agent
  of the library team (its scope is not `tenant`) also `agent_definitions.manage`.
  An agent the organisation runs itself (scope `tenant`) never holds `sources:write`,
  `changes:write` or `proposals:review`: the watch feed and the review queue are the
  library team's, and registration refuses them with 422 `scope_not_for_kind`. Such
  an agent keeps `agent-runs:write`, which the log of its model calls asks for.
  A revoked identity is never registered again.
  Registering or revoking an agent access principal needs `agent_access.manage` and a
  step-up. Each writes an audit row. A person never approves or rejects a proposal
  that a principal they registered filed, so the person who registers the library
  agents' principals is not their reviewer. There is no key to show, hash, rotate or
  leak.
- **Every request, from a person or a machine.** A JSON body larger than
  `REQUEST_BODY_MAX_BYTES` (default 2 MiB, between 64 KiB and 30,000,000 bytes) is
  refused with 413 `payload_too_large` before the caller is known; a form that carries
  a file keeps the limit of its own route, and a form from a caller nobody knows is
  refused with 401 before the server reads the upload. Text that holds a NUL character, which
  PostgreSQL does not store, is refused with 400 `bad_request` on every route. The API
  reads the client's address and the scheme from the forwarded headers.
  `FORWARDED_TRUSTED_NETWORKS` names the proxy
  ranges it believes; while it is unset the API believes one hop from any peer, and
  Terraform does not set it yet (section 10). Every answer under `/api` carries
  `Cache-Control: no-store` unless its route sets another value.

### 4.3 Requirements ID as amended

| ID | SEB edition |
|---|---|
| ID-01 | Changed: a person joins by their first Entra ID sign-in, with the roles SEB assigned in Entra ID. No invitations |
| ID-02, ID-03 | Replaced: Entra ID is the only way in; no code, no passkey, no password in the app |
| ID-04 | Changed: a person sees and ends their sessions. Credentials are Entra ID's |
| ID-05 | Removed: recovery is Entra ID's |
| ID-06 | Changed: step-up is a fresh Entra ID sign-in under the authentication context, recorded on the audit event |
| ID-07 | Replaced by SEB's Conditional Access policies |
| ID-08 | Kept: idle and absolute session limits as settings, and the organisation's own limits inside the bounds of section 4.1 |
| ID-09 | Kept: permissions are code, roles are rows; system roles come from Entra ID app roles; the organisation always keeps one admin |
| ID-10 | Replaced: machine principals with scopes and workload tokens, revocable, with last use; no keys |
| ID-11 | Kept: the security log of sign-ins, refusals, role changes from Entra ID, step-ups and machine calls |
| ID-12 | Replaced: Entra ID is the identity provider; SCIM is not needed because sign-in provisions just in time and app roles are read at every sign-in. Deprovisioning: a person removed from the app's assignment in Entra ID can no longer sign in, and an admin deactivates them in the app at once. A sign-in or step-up whose token names no app role removes the person's roles and ends all their sessions. A session that nobody touches ends at its idle or absolute limit (O-05) |
| ID-13 | Replaced: the internal load balancer and Conditional Access limit where people sign in from |

## 5. Permissions and roles

PRD section 6 stays, with these changes (D-154):

- The seven system roles are active again, each mapped to an Entra ID app role. The
  single-role mode of D-136 ends. Reader is the default role.
- Removed: `tokens.create`, `tenants.manage`, `support_access.grant`.
- New: `feedback.create` (every system role and both library team roles) and
  `feedback.manage` (admin).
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
| `0100_*.sql` to `0230_*.sql` | Changes a module port or a fix needs, each in a file of its own: `0100_footprint_one_pending.sql`, `0120_proposal_approve_all_run.sql`, `0140_register_decide_all_run.sql`, `0160_source_fetch.sql` (it adds `source_fetch`, the source gateway's queue and cache), `0200_feedback_for_library_roles.sql`, `0220_outbox_next_attempt.sql`, `0221_scheduled_job_outcome.sql` and `0230_model_call_idempotency.sql` (it adds `ai_generation.idempotency_key`, unique within a run, and an index on `source_fetch` by principal and time) |

Table disposition:

- **Renamed:** `tenant` to `organisation` (one row), `tenant_content_language` to
  `content_language`. `owner_tenant_id` on library-zone rows becomes `private`.
  `step_up_assertion_id` becomes `step_up_event_id` on `audit_event` and
  `footprint_history`. `api_key_id` becomes `machine_principal_id` on `agent_run`,
  `agent_access_call` and `login_event`.
- **Kept with the old word in the name:** `proposed_by_api_key_id` and
  `reviewed_by_api_key_id` on `proposal`, `confirmed_by_api_key_id` and
  `suggested_by_api_key_id` on `change_obligation` and `change_term`, and the two
  `change_type_..._by_api_key_id` columns on `regulatory_change`. Each now holds the id
  of a machine principal; there is no API key.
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
- New: `GET /auth/sign-in`, `GET /auth/step-up`, `POST /auth/sign-out`,
  `GET /auth/sessions` and `DELETE /auth/sessions/{id}`; the machine principal routes
  (`/agent-principals` and `/agent-access/{entryId}/principals`, each with a `revoke`
  route); `/feedback` (section 9); the source gateway's `POST /source-fetches` and
  `GET /source-fetches/{id}` for agents, and `POST /agent-runs/{runId}/model-calls`,
  where an agent logs a model call (section 8); `GET /tenant/members/{userId}`; and
  the system health routes under `/console/system-health` (section 10).
  `/auth/callback` is where Entra ID returns to. The sign-in handler answers it, and
  it is not a published operation.
- The watch and agent-run writes accept an `Idempotency-Key` header and do not read
  it. They are idempotent by their data (a stable key, a document's address, an
  event's label), and `contract-parity.allow` says so. The model-call route reads its
  key: the same key with the same values under the same run answers the first row and
  adds no cost, and the same key with other values answers 409 `idempotency_conflict`
  (section 8).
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
  opens every run, applies budgets and schedules, and starts the agent on Agent
  Runtime through `IAgentRunner` with one start message that holds exactly `runId`,
  `agent`, `agentVersion`, `trigger`, `model`, `scope` and `request`. The agent opens
  no run of its own and refuses every other message before any model call.
  `agentVersion` must equal the definition version the agent was built from, so what
  runs is the version the app pinned and published. The agent calls back into the
  agent API (AGT-01) with its Google ID token: source checks, changes, proposals, the
  log of its model calls and the run's close. A principal works only under a run it
  owns. The API still publishes `POST /agent-runs` for the principal of a library
  team agent; the agents in `agents-adk` do not call it.
- **Which agents.** Three run on Agent Runtime: `watch-sweeper`, `library-confirmer`
  and `scope-researcher`. `library-translator` and `library-baseline` (D-149) are
  jobs of the .NET worker and are not deployed as agents: the translator calls the
  model through the app's own adapter every `LIBRARY_TRANSLATION_MINUTES` (10), for at
  most `LIBRARY_TRANSLATION_RUN_MAX` (100) records and `LIBRARY_TRANSLATION_RUN_MAX_S`
  (300) seconds a run, each call within `LIBRARY_TRANSLATION_TIMEOUT_MS` (120,000), and
  the baseline filing files what is due every `LIBRARY_BASELINE_FILING_MINUTES` (60).
  `tenant-source-watch` stays retired.
- **Model calls.** An agent logs every model call through
  `POST /agent-runs/{runId}/model-calls` (scope `agent-runs:write`): the model, the
  tokens, the cost and the prompt's hash. The API writes the row to `ai_generation`,
  adds the cost to the run and holds SEB's own agents to the monthly cap. The agent
  tries a lost log call again, `CW_MODEL_CALL_LOG_ATTEMPTS` (3) times in all, and
  then fails the run, so no answer is used that the log does not hold. Each call
  carries an `Idempotency-Key` of at most 200 characters, the same on every attempt,
  so a retried log is one row and one cost; a replay is answered even after the run
  closed and writes one `agent_run.replayed` audit row. A call that failed is logged
  too, with `failed: true`, the stop reason `failed`, no output and an estimated
  input cost, so a failed call counts toward the monthly budget (AGT-S17, AGT-S18).
- **Limits of a run.** The agent counts its model calls, fetches, changes, proposals,
  decisions and re-checks against the definition's budgets. A budget key that is
  missing stops the run and never means "no limit". A run ends after
  `CW_RUN_MAX_SECONDS` (10,800). The app holds its own limits as well: the fetch
  budget of the pinned version, `WATCH_RUN_MAX_CHANGES`, `WATCH_RUN_MAX_PROPOSALS`,
  `WATCH_RUN_MAX_RECHECKS`, and `AGENT_RUN_MAX_MINUTES` (360), after which the app
  closes the run itself.
- **Releasing an agent.** The newest definitions are watch-sweeper v4,
  library-confirmer v6 and scope-researcher v4, all with `status: draft`.
  `deploy.py` refuses a draft unless `--allow-draft` is given, and never deploys a
  retired version. The reference data publishes older versions, and the app
  publishes in order only, so a deployed agent refuses every run until an admin has
  published up to the version it was built from. `agents-adk/README.md`, "Releasing
  an agent", has the steps.
- **Models.** Gemini through Vertex AI, through the EU multi-region endpoint so that
  machine-learning processing stays in the EU. The model is a setting
  (`GEMINI_MODEL`), which production requires, because which Gemini version the EU
  endpoint serves changes by model (O-03). D-148 (a model per agent) stays, with the
  models SEB allows on Vertex AI in the EU. The model line of the newest definitions
  and the default of the two Terraform variables are placeholders until SEB approves
  a model, and the seeded `agent_version` rows of the older versions still name
  another provider's model (section 15). The embedding model is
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
  - A site that answers the fetcher with a browser challenge gives no page. The fetch
    ends as `failed` with the reason `bot_challenge` when the answer carries the header
    `x-amzn-waf-action` or `cf-mitigated: challenge`, so an agent never reads the
    challenge as a page that says nothing.
  - A developer reads a page the way an agent gets it with the image's sixth command,
    `ComplianceWatch.Api fetch-source URL [--summary]` (`scripts/fetch-source-seb.sh`).
    The command runs the worker's own fetcher with the same allowlist, proxy, limits
    and screen, reads no database and stores nothing. In production it prints the
    summary only, because a container's output is its log and a page's text never
    goes to a log. `scripts/check-sources-seb.py`
    runs it over every registered source of the library baseline under the default of
    `regulator_hosts`. `docs/runbooks/SEB_SOURCE_CHECK.md` says when to run the check
    and holds its results (section 15, O-23).
  - The agent gets a flagged page as untrusted text with its flags. Its runner names
    the flags with what the agent then files, and refuses an approval that cites a
    flagged page (`risk_flagged`) before it is sent. The app does not rest on that:
    when an agent files a proposal, a batch, a change, a document or a finding, the
    app adds the flags of every cited page that the gateway flagged. A write that
    names a run is matched against that run's fetches. A machine write that names no
    run is matched against the same principal's fetches inside `FETCH_RETENTION_DAYS`.
    A cited address is compared, in its normalised form, with the address asked for
    and with the address after redirects (AGT-S19, PRO-S22, WAT-S13). A flagged
    proposal or change is decided by a person: an agent's approval answers 409
    `risk_flagged`, an agent may still reject, and approve-all leaves a flagged row
    out (PRO-S23). One gap stays: an agent that approves a proposal and leaves out
    the citation of a flagged page of its own run is not refused by the app
    (section 15).
  - A person's "check this address" request fetches nothing in the API. The address
    must pass the same rule before the run opens, and never names a standards
    publisher's site (`url_not_allowed`). It is stored as the gateway will fetch it,
    and the organisation's agent asks the gateway for it under that run and its fetch
    budget.
  - A page fetched less than `FETCH_CACHE_MINUTES` (15) ago answers without going
    out, unless the site answered it with a status of 400 or above. Each request and each outcome has an audit row that names the address and
    never the page's text.
  - Agents stay inside the sector scope (AGT-08): the allowlist holds regulators'
    and legislators' hosts only, and a blocked page is a refused fetch that nothing
    works around.
- **Budgets.** The monthly budget per agent stays (D-147), counted from the logged
  model calls. A scheduled run that the cap pauses tells the people who manage
  agents.

## 9. Feedback (new group FBK)

The people who use Compliance Watch tell the product team what they want and what
looks wrong, without leaving the screen they are on.
The app spec with the scenarios in full is `backend/apps/feedback/app.md`.

### 9.1 Requirements

| ID | Requirement | P | R |
|---|---|---|---|
| FBK-01 | Every signed-in screen offers "Send feedback" in the account menu. It opens a dialog to send an idea, an improvement or something that looks wrong: a category, a title (1 to 200 characters) and a description (1 to 5000). The app adds the page's path (without query or fragment), the app version and the browser. No screenshots | M | SEB 1 |
| FBK-02 | A person sees what they sent, its status and the team's answer, on "My feedback", and is notified when the team sets its status or answers it | M | SEB 1 |
| FBK-03 | A person holding `feedback.manage` lists all feedback, filters it by status, category and open or closed, and sets the status and an answer. A closed status needs an answer. Concurrent changes are refused (`If-Match`) | M | SEB 1 |
| FBK-04 | Categories and statuses are vocabularies (`feedback_category`: idea, improvement, bug; `feedback_status`: new, under review, planned of kind open, done and declined of kind closed) that an admin extends. Feedback text never reaches a log, analytics or a model; the audit row names the feedback, its category and its status, never what the person wrote. A person sends at most `FEEDBACK_PER_HOUR` (default 20) in an hour | M | SEB 1 |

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
| NFR-02 | Kept: API under 250 ms server time (`Server-Timing: app`, a warning above `API_BUDGET_MS`), screens under 500 ms, hybrid search under 800 ms (also `POST /instruments/search`, whose vector leg ranks exactly only up to `SEARCH_EXACT_MAX_CHUNKS`, default 15,000, measured at about 115 ms), Ask's first token under 2 s |
| NFR-03 | Kept |
| NFR-04 | Changed: SEB's own Google Cloud project in an EU region (europe-north1 by default, europe-north2 possible), internal ingress only, CMEK on the database, the files, the image registry, the secrets, the audit log bucket and the key ring, Vertex AI through the EU endpoint. The assurance pack becomes SEB's internal security review (O-07) |
| NFR-05 | Removed: no billing |

Operations:

- **Deploy.** GitHub Actions builds the two images and pushes them to Artifact
  Registry with Workload Identity Federation (no service account keys), runs the
  `migrate` job, gives `api`, `worker` and `web` each a new revision that takes no
  traffic, and moves the traffic of all three only after every revision has passed
  its startup probe. A revision that does not start stops the run while the old
  revisions still serve; until that deploy is finished the traffic stays where it
  is, also for a Terraform change to the service. There is no canary and no
  automatic move back. Deploys start by hand (O-08), in the GitHub environment
  `gcp-production`. The workflow refuses a commit that has no successful run of the
  workflow "SEB edition" started by a push or by hand (a run for a pull request
  does not count, because it tests a merge commit), and it names each image by its
  digest, never by its tag. The identity federation accepts the deploy workflow's
  own file and branch (`workflow_ref`). Railway stays for the multi-bank product
  and is not used by this edition.
- **Images.** The API image is published without the journeys' seed, so neither
  its code nor its test people are inside the image that runs. The workflow "SEB
  edition" starts the API image and asks `/live/` and `/health/`, and Trivy scans
  the packages of the three images that run (API, web and the ClamAV sidecar by
  the digest Terraform deploys) at MEDIUM and above, unfixed findings included,
  against the dated acceptances in `.trivyignore.yaml`.
- **Logs and errors.** JSON logs to Cloud Logging with the request id, and for the
  worker the job or the outbox event. An error line holds the exception's type and
  its stack frames, never its message. Error Reporting is not used. A log holds a
  person's name and id at most, and of a fetched page the host and the outcome at
  most.
- **Alerts.** Alert policies match log lines of severity ERROR or above from the API
  and the worker, the share of 5xx answers of the API at the load balancer
  (`alert_api_error_ratio`, 0.1), a connection the egress proxy refused, a
  connection the agents' firewall rule denied, the database's processor, disk and
  connections, and a private uptime check of the app's own address, which asks the
  web server for a static file and so does not prove the API. SEB names the
  notification channels (`alert_notification_channels`). There are no
  service level objectives, no budget alert and no runbooks for GCP yet (section 15).
- **Audit logs of the project.** Data Access audit logs are on. They go to the log
  bucket `cw-audit` in the region, under its own key, for `audit_log_retention_days`
  (400). The variable `siem_sink_destination` adds a sink to SEB's SIEM. That is the
  project's audit log, not the app's own audit trail: the stream of INT-03 is not
  built (section 11).
- **Probes.** Cloud Run starts the API and the worker on `/health/` and restarts them
  on `/live/`, which does not touch the database. The web service answers its probes
  on `/robots.txt`.
- **Worker.** A failed outbox delivery waits `OUTBOX_RETRY_BACKOFF_S` (60) and then
  twice as long each time, up to `OUTBOX_MAX_ATTEMPTS` (10); `OUTBOX_CONCURRENCY` (4)
  deliveries run at once. A person holding `system.health` reads the state of the
  jobs and the dead events and sends a dead event again
  (`/console/system-health`, a console screen of the same name). `DB_POOL_MAX_SIZE`
  (30 for each process, set by Terraform) limits the database connections: twelve
  instances at most make 360 against the database's 400, and nothing checks that
  sum when `api_max_instances` changes.
- **Settings.** Terraform derives the settings that name the environment, the
  database, Entra ID, the proxy, the hosts and the keys, and it sets the tunable
  ones to their defaults. `settings_overrides` changes a tunable setting only; a
  derived setting, a secret or a proxy variable in it stops the plan.
- **Network.** The API and the jobs, the worker, and the web server each have a
  subnet of their own. The web server reaches no private address (it calls the API
  on its own address and nothing else), the worker alone reaches the regulator
  sites through the proxy, and every workload sends all its traffic through the
  network. The proxy is not the only way to a Google API: Private Google Access
  reaches Google's services from the subnets, another project's bucket included,
  and only VPC Service Controls close that. That perimeter is SEB's to draw (O-21).
- **Client address.** The security log and a person's list of sessions record the
  address the forwarded headers give. Google's load balancer adds two addresses, the client's and
  then its own, so with one hop believed the API most probably records the load
  balancer's address. Measure the peer and the header on the first deploy, then set
  `FORWARDED_TRUSTED_NETWORKS` (O-22).
- **Egress allowlist.** One Terraform variable, `regulator_hosts`, feeds the app's
  `FETCH_ALLOWED_HOSTS` and the proxy's URL list. The proxy matches a listed host
  exactly; the app also accepts its subdomains, so a subdomain has to be listed to
  get through. A second variable, `register_hosts` (`api.gleif.org`, `www.fi.se` and
  `euclid.eba.europa.eu` by default), feeds a proxy rule for the worker's subnet
  only; an agent cannot ask for those hosts. The fetch limits are settings with
  bounds checked at boot:
  `FETCH_MAX_BYTES`, `FETCH_MAX_CHARS`, `FETCH_TIMEOUT_SECONDS`,
  `FETCH_PARSE_SECONDS`, `FETCH_MAX_REDIRECTS`, `FETCH_MAX_LINKS`,
  `FETCH_CACHE_MINUTES`, `FETCH_RETENTION_DAYS`, `FETCH_STUCK_MINUTES` and
  `FETCH_CONCURRENCY`.
- **Mail.** An SMTP relay inside SEB (`SMTP_HOST`) sends notifications and the
  digest. The worker refuses to start in production without `SMTP_HOST` and
  `MAIL_FROM`, and a production plan without `smtp_host` and `mail_from` fails
  before it applies. In production the worker sends only over STARTTLS. The firewall lets the
  worker reach only the ranges in `smtp_relay_cidrs`, which is empty by default, so
  no mail leaves until SEB sets it (O-14).
- **Calendar feed.** The API keeps the roadmap calendar as a subscription by a
  token address (`/calendar-feeds`, `GET /calendar/feed.ics?token=`); making a feed
  needs a step-up, and the screen copies the address. Outlook cannot reach an
  internal-only address, so the subscription works only for a calendar client inside
  SEB's network unless SEB publishes the feed through its own gateway. Whether the
  edition keeps the token address or offers a download of the `.ics` file is open
  (O-06). The token is part of the address, so the load balancer's request log is
  told to leave out the requests for the feed.
- **Web server.** Every page is rendered for its request and carries a content
  security policy with a nonce of its own: `script-src 'self' 'nonce-…'
  'strict-dynamic'`, with no `'unsafe-inline'` for scripts. Styles keep
  `'unsafe-inline'`, because a style attribute cannot carry a nonce. No page is
  cached by a shared cache.
- **Backups.** Cloud SQL automated backups and point-in-time recovery; the bucket has
  object versioning.

## 11. Requirement disposition

Everything not listed here is kept as the PRD states it, read with "the bank" as SEB.

| Group | SEB edition |
|---|---|
| ID | Section 4.3 |
| TEN | TEN-01 kept as the organisation's profile. TEN-02, TEN-03, TEN-04, TEN-05 kept. TEN-06 removed (no vendor support access). TEN-07, TEN-08 kept; GLEIF, Finansinspektionen and the EBA register are on the worker's own proxy list `register_hosts`, not on the source gateway's allowlist |
| VOC, FP, INV, PRO, WAT, REG, CAS, SRC, HOM, COL | Kept. WAT-06 kept as SEB's own sources. HOM-04 calendar feed as section 10 says. COL-02 also notifies a feedback sender (FBK-02) |
| AGT | Kept, on Agent Platform (section 8). AGT-03 and AGT-04 apply to SEB's library team and SEB's own agents alike |
| ACC | Kept, except ACC-03: credentials are machine principals and a person's own Entra ID token (section 4.2). ACC-08 tenant reach stays as SEB's switch for letting its own agents read the register; `backend/apps/agents/app.md` marks it `changed (SPEC 2)` because the other half of it, row-level security between banks, is gone |
| OWN | Kept: SEB's private records stay private, never indexed and never a model input |
| REP, INT | Kept as requirements. Built in .NET: the export job with its status, and the case file export. Every other export kind answers 501 `not_built`, and the dashboard (REP-01) is not built. REP-04 tenant export and exit removed; a full export for SEB's own archive stays as a requirement that no scenario describes yet. INT-03, the stream of the app's audit trail to SEB's SIEM, is not built |
| AUD | Kept. The purge of AUD-04 is not built in .NET |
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
   does. People approve them, and a later filing files what those approvals made due.
   The worker files what is due every `LIBRARY_BASELINE_FILING_MINUTES` (60; 0 switches
   it off), so no person reruns the job. Unlike Django, an approval does not queue the
   next filing or the translations at once: both wait for their schedule. An entry the
   proposal door refused is audited once (`library_baseline.entry_refused`) and the
   schedule files it again only when its words change; the command asks again, and a
   source the registry refuses stops no other.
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
| O-05 | Whether a person removed in Entra ID must lose open sessions at once (needs a Graph lookup or an event) | The next sign-in or step-up that names no role ends every session; an untouched session ends at its idle or absolute limit; an admin can deactivate at once |
| O-06 | Whether SEB publishes the calendar feed through a gateway Outlook can reach, or the edition offers a download of the `.ics` file | The code keeps the subscription by token address; there is no download |
| O-07 | Which SEB security review replaces the assurance pack | The assurance pack's content as input |
| O-08 | Whether deploys to production need an approval in GitHub environments | Manual dispatch only, of a commit whose "SEB edition" run succeeded, with each image named by its digest, in the environment `gcp-production` |
| O-09 | Whether data from the multi-bank product moves to the SEB edition | Start from reference data |
| O-10 | Which regulator and register sites the egress allowlist holds at go-live | Terraform's `regulator_hosts`: every host the library baseline's registered sources name. The app's own register calls have a list of their own for the worker, `register_hosts`: `api.gleif.org`, `www.fi.se` and `euclid.eba.europa.eu` |
| O-11 | Which region hosts the agents, since Agent Runtime is not offered in europe-north1 or europe-north2 | `agent_region = europe-west4` |
| O-12 | Whether the Entra app signs in with a federated credential or a client secret | Federated credential, no secret |
| O-13 | The internal host name, its certificate from SEB's CA and the DNS records SEB's clients use | Variables `app_host` and `certificate_manager_certificate` |
| O-14 | The SMTP relay host for the briefing and notifications, the address ranges it answers on and the sender address | Variables `smtp_host`, `smtp_relay_cidrs` (empty, so no mail leaves) and `mail_from` |
| O-15 | One GCP project per environment, the Terraform state bucket and the reviewers of the `gcp-production` GitHub environment | `infra/gcp/README.md` |
| O-16 | Whether the migrator keeps a password or moves to IAM, which means changing the triggers' `session_user` check | Password in Secret Manager |
| O-17 | Whether ClamAV may run as a sidecar of the worker, since Cloud Run services take no raw TCP | Sidecar |
| O-18 | Customer-managed keys for the agents, which Agent Runtime supports only with a key in the agent's region | Not set; sessions in memory, telemetry off |
| O-19 | Whether the edition needs a second region for the database, the files and the services | Not built; `infra/gcp/README.md`, "Known gaps", says what it needs |
| O-20 | Whether images must be signed and Cloud Run must refuse an unsigned one (Binary Authorization) | Not built; deploy by digest of a commit that passed the checks |
| O-21 | Whether the project sits inside a VPC Service Controls perimeter | Not built; the firewall and the proxy are the limits for a host outside Google, and nothing stops a call to a Google API of another project (section 10) |
| O-22 | Which peer address and which forwarded addresses the API sees behind SEB's load balancer | `FORWARDED_TRUSTED_NETWORKS` unset: one hop believed from any peer (section 10) |
| O-23 | How the agents read EU law. On 2026-12-15 `eur-lex.europa.eu` answered the fetcher with a browser challenge from the build network, and the Publications Office (`publications.europa.eu`) served the same acts without one (`docs/runbooks/SEB_SOURCE_CHECK.md`). Reading through the Publications Office needs three changes to ADR 0077's rule: a language on the fetch request, an `Accept` header that prefers a document, and a redirect to `http://` on an allowed host followed as https. The first step is to run the check from SEB's network | Nothing is changed: a fetch of EUR-Lex that meets the challenge ends as `failed` with `bot_challenge`, and `publications.europa.eu` is not on `regulator_hosts` |
| O-24 | What SEB's token for a person looks like: who issues it, its format, its claims (object id, tenant, roles, authentication context, sign-in time, address) and its audience. Alex cannot share a real one (2026-12-17) | A placeholder: the claims of Entra ID's v2.0 tokens that section 4.1 names, read in one place in the API (ADR 0079) |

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
truncates to a smaller `output_dimensionality`. The facts the review's fixes rely on
are in the same log under "SEB edition review fixes" and, for the infrastructure, in
`infra/gcp/VERIFICATION.md`.

## 15. State of the build (2026-12-16)

The .NET API in `backend-dotnet/` publishes 264 operations on 220 paths, counted from
`backend-dotnet/openapi.json`; 259 carry an operation id and the five `/auth` routes carry
none. 22 of them exist only in this edition (section 7), and 48 operations of Django's
contract are removed. `ContractParityTests` holds the published contract to Django's
`/openapi.json` except for the differences `backend-dotnet/contract-parity.allow` names
with a reason. The frontend's types are generated from the .NET contract
(`generate-types-seb.sh`). Not every part of the Django app is ported: the list at the end
of this section names what is missing.

Each count below comes from `bash scripts/prepush-seb.sh --all`, run at commit `56ba67af` on
2026-12-16, unless the line says otherwise. Every gate of that run passed. In this sandbox the
two images were built with the network proxy's certificate added to the build stages only;
the committed Dockerfiles are unchanged:

- `dotnet build` with warnings as errors gave 0 warnings and 0 errors. `dotnet test` ran
  442 tests against PostgreSQL with pgvector: 442 passed, 0 failed, 0 skipped. 100 of them
  are the source gateway's (`SourceGatewayTests`), with a stub in place of the outside
  world.
- `backend-dotnet/scripts/requirements_coverage_seb.py` reported 133 requirements, 5 of
  them removed, and 359 scenarios, 48 of them not in the edition. Of the 276 applying
  `@integration` scenarios, 192 have a .NET test that carries the ID and 84 are named in
  `backend-dotnet/requirements-coverage.allow`, which can only shrink. All 162 applying
  `@e2e` scenarios have a `@seb` journey that runs or a `test.fixme` with its cause.
- `backend-dotnet/scripts/use_cases_seb.py` reported 20 use cases with 647 steps and 204
  slices, 152 of them Verified. 123 of the 128 applying requirements are served by a step
  and 292 of the 311 applying scenarios are in a slice; the rest are in the use cases'
  supporting information (`docs/seb/use-cases/README.md`).
- The frontend's unit tests: 2,412 tests in 224 files passed, with coverage of 99.73 %
  of statements, 98.42 % of branches, 99.71 % of functions and 99.89 % of lines. Lint,
  typecheck, the message check and the production build passed too.
- The `@seb` journeys: 205 tests in 23 files ran against the real .NET API, a stand-in
  Entra ID server and a production Next build on a freshly seeded database. 190 passed
  and 15 are `test.fixme`, each with its cause (`docs/reviews/SEB_EDITION_REVIEW_2026-12-15.md`
  section 7.7).
- The agents' offline tests: 155 passed (`pytest` in `agents-adk/`).
- The API image started and answered `/live/` and `/health/`. Trivy found no package
  finding in the two images or in the ClamAV image beyond those `.trivyignore.yaml`
  accepts, and CodeQL (`security-extended`) found nothing beyond the accepted
  fingerprints in the C# or in the agents' Python. gitleaks and osv-scanner found nothing.
- Terraform: `infra/gcp/tests/plan.tftest.hcl` holds 25 plan tests on mocked providers;
  `fmt`, `validate` and all 25 passed. They hold, among other rules, that the agents' subnet reaches
  only the load balancer and that only the worker's subnet reaches a regulator's site or
  a register.

Not yet done or not yet proven:

- **Nothing has run for real.** No part has run in a real GCP project, against SEB's
  Entra ID tenant, on Agent Runtime or against a real Gemini model (section 13). The
  sign-in tests give the API the claims of a token that is already checked, so the
  framework's own checks of signature, issuer and nonce are not exercised. The source
  gateway has served no real page to an agent, and the proxy's behaviour is read from
  Google's documentation, not observed. The live register readers ran only against their
  stand-in.
- **Sources the agents cannot read yet.** The fetcher ran once outside the app, from the
  build container's network and not from SEB's (`docs/runbooks/SEB_SOURCE_CHECK.md`,
  2026-12-15). 46 of the 54 registered source addresses gave a page with text. Eight did
  not: EUR-Lex (a browser challenge; O-23), the Lithuanian register of legal acts and
  Lietuvos bankas (a browser challenge), De Nederlandsche Bank (403), the address of
  Finansinspektionen's regulations in `sources.json` (404), and three pages that build
  themselves in the browser and give no text (Retsinformation, Finanstilsynet's news
  list, Riigi Teataja). Two readable pages are flagged `embedded_instructions` on
  ordinary content (`www.fca.org.uk/news`, `www.fma.gv.at/feed/`), so what an agent files
  from them waits for a person. The addresses in `sources.json` are not corrected.
- **Before the first deploy.** `FORWARDED_TRUSTED_NETWORKS` is unset, so the API most
  probably records the load balancer's address as the client's (O-22). No mail leaves
  until `smtp_relay_cidrs` is set (O-14). The liveness probes need the image that answers
  `/live/`, so the image and the Terraform go out together. `GEMINI_MODEL` and the
  agents' model line are placeholders (O-03).
- **Agents.** The newest definitions are drafts, and the reference data publishes older
  versions whose rows name another provider's model; a deployed agent refuses every run
  until an admin publishes up to its version (section 8). scope-researcher's principal
  needs the scope `agent-runs:write` to log its model calls, which also lets it change
  its own run. The app does not refuse an agent's approval when the agent leaves out the
  citation of a flagged page that its own run fetched; whether any flagged fetch of a
  confirming run should block its approvals is a decision not yet taken. A replayed
  document on `POST /changes/{id}/documents` and a correction of a change's facts add no
  gateway flags. The estimate of a failed call's input does not count the tool
  declarations. The start message is not signed: IAM on the deployed agent is the only guard. No
  evaluation has run against Gemini, and library-confirmer has no labelled cases.
- **Not built in .NET.** The retention purge (AUD-04). The stream of the app's audit
  trail to SEB's SIEM (INT-03). Every export but the case file (the kinds `cases`,
  `committee_pack`, `inventory`, `changes`, `audit_log`, `configuration` and
  `tenant_export` answer 501 `not_built`) and the dashboard (REP-01). A notice to the
  reviewers when a person reports a problem with a library record. The filing of a
  console re-tag's batch. A reranker for search.
- **Access.** A session keeps the stored roles of a person whose roles Entra ID removed
  until their next sign-in or step-up, or the session's limit (O-05). A sign-in that
  takes the last administrator's role is not refused. A person whose Entra ID account
  was made again with the same address cannot sign in, and no screen repairs it. The
  `step_up_event` row is written without an audit row. A session that ends while a
  person writes keeps the screen and asks them to sign in again in a window; the write
  is sent again by the person, never by the page. A sign-in that Entra ID refuses
  there reports to that window.
- **Tests and journeys.** 84 applying `@integration` scenarios have no .NET test that
  carries their ID; the allow file says for each why, and which test covers which part.
  15 journeys are `test.fixme`. Writing the use cases found more gaps between the
  scenarios and the code, listed in section 7.8 of the review record: among them, a
  compliance officer has no route to propose a private record (PRO-S12), the
  organisation's own agent cannot file controls (OWN-05), every sign-in creates a
  membership (ID-S32), and the health check has no worker ping (ADM-S5). Three tests that depended on
  what other test classes left in the shared test database were made independent in
  commit `7c2f1731`: the briefing test HOM-S3, the cases test that disturbed the
  library's INV-S16 and INV-S19 test, and the what-applies test ACC-S5. The roadmap test
  `WatchTests.HOM_S4_...` failed once under load on another branch, and no later run
  repeated the failure; its cause is not known.
- **Infrastructure.** No second region (O-19), no image signing or Binary Authorization
  (O-20), no VPC Service Controls (O-21), no customer-managed key for the agents (O-18),
  no service level objectives, budget alert or runbooks for GCP. Terraform cannot set
  the agents' limits and prices, and `gemini_model` and `agent_model` are two variables
  that can drift apart. Dependabot targets `main` and has no entry for the edition's
  folders, so the edition's branch gets no update pull requests. Agent Runtime installs
  an agent's packages without checking their hashes.
- **Smaller findings of the review that are still open.** The review record
  (`docs/reviews/SEB_EDITION_REVIEW_2026-12-15.md`) gives each one with its evidence.
  - Logs: the load balancer's request logs keep the query string of a request, a search
    text included, which goes against the rule that tenant content never reaches a log
    (the calendar feed's requests are left out of that log). The inventory's obligation
    search sends its phrase in the body of `POST /instruments/search` (INV-S25), and so
    does a regulation page's search for a person who may search; the name search of
    `GET /instruments?q=` and `GET /obligations?q=` still carry it in the address. The database library's own
    lines no longer carry the database's error text: the three events that embedded it
    are switched off, and the error is logged once, by its type and frames.
  - API: a body that cannot be bound answers 400 `bad_request` with no list of fields.
    The check that keeps an agent from approving a kind only a person may approve does
    not refuse an unknown kind, and filing refuses such a kind first. The agent access
    and feedback limits count before they insert, and the calendar feed counts for each
    token prefix. A stream from Agent Runtime that breaks has no test.
    Feedback has no export and sends no mail to the people who build the app.
  - Screens: some refusals (`validation_error`, `unknown_key`, `invalid_transition`)
    show the API's English text in the Swedish screens. The screens exist in English and
    Swedish only, the sign-in screen is always in the default language, and a time is
    shown without its zone. A screen that polls a running job keeps the session alive.
    Five lists read one page of 100 (agent access entries, organisation units, products,
    the organisation's own agents, the library watch list). No automated accessibility
    check runs.
  - Build: the workflow holds no coverage floor for the .NET tests. No lock file pins
    the NuGet packages, the agents' requirements carry no hashes, and a person deploys
    the agents from a workstation.
  - Text beside the code: some lines of "Known gaps" in `infra/gcp/README.md` are stale.
    The pins table in `CLAUDE.md` section 4 describes the other edition's stack and
    still lists packages this edition does not use, `input-otp` among them.
- **Other limits known today.** Ask's log rows carry no token counts. Rate limits count
  in each API process. A mail can go twice when the worker stops between the relay's
  answer and the saved row. Search timing is measured with a stand-in embedder on
  invented data (98 to 201 ms for 100,000 chunks inside the scope), not with the real
  model. Some first reads in the journeys exceed the 250 ms budget on a cold process.
