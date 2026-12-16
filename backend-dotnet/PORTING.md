# Porting a Django app to the .NET 11 backend (SEB edition)

This brief is for each person or agent that ports one group of Django apps into
`backend-dotnet/`. Read it in full before you write code. The SEB edition spec is
`docs/seb/SPEC.md` when it exists; until then this brief and the facts below decide.

## 1. What changes and what stays

SEB runs Compliance Watch inside its own GCP environment as the only organisation.
Keep the behaviour of the Django app, rule by rule, with these amendments:

- One organisation. There is no `tenant_id`, no row-level security and no tenant
  switch. The `organisation` table has one row
  (`5eb00000-0000-4000-8000-000000000001`) and replaces `tenant`. Where Django had
  `owner_tenant_id` on a library-zone row (a bank's own record, "OWN"), the row now
  has `private boolean`. `tenant_content_language` is now `content_language`.
- Sign-in is Entra ID. Passkeys, emailed codes, invitations, device links, the
  support-access grant, API keys, personal access tokens, the tenant console, tenant
  exit and billing are gone. Do not port routes, rules or tests for them.
  A route whose only purpose was one of these is dropped. A rule that mentions them
  is reduced to what remains (for example a member is created by the first Entra ID
  sign-in, not by an invitation).
- Agents and tools call with Google or Entra ID workload tokens that map to a
  `machine_principal` row with scopes. `api_key_id` is now `machine_principal_id` on
  `agent_run`, `agent_access_call` and `login_event`. The columns that end in `_by_api_key_id` on
  `proposal`, `change_obligation`, `change_term` and `regulatory_change` kept their
  names and hold a machine principal's id (docs/seb/SPEC.md section 6).
  `Caller.Kind == Machine` replaces "API key caller".
- A person's step-up is a fresh Entra ID sign-in (`step_up_event`), not a passkey
  assertion. `step_up_assertion_id` columns are now `step_up_event_id`. Gate it
  with `.RequireStepUp()` exactly where Django had `@requires_step_up`.
- Celery tasks become `IScheduledJob` (a fixed interval) or `IOutboxHandler` (a
  topic). Redis is gone. Sentry is gone (logging only).
- Model calls go through `ILlm` and `IEmbedder` (Gemini on Vertex AI in the EU
  endpoint), agent runs through `IAgentRunner` (Agent Runtime), files through
  `IObjectStorage` (GCS), scanning through `IVirusScanner`, mail through `IMailer`
  (an SMTP relay). See `Platform/Adapters/Adapters.cs`. Every model call is logged as
  Django logged it (`ai_generation`).
- The API contract stays: the same paths under `/api/v1` (the `/tenant/...` paths
  keep their names so the screens keep working), the same methods, query
  parameters, camelCase JSON field names, status codes and problem `code` values,
  the same `{items,total}` pages. Name each C# request and response record exactly
  as the Django schema component in `/openapi.json` (for example `ObligationOut`),
  and give each route `.WithName(<the Django operationId>)`, so the generated
  TypeScript types keep their names.

The invariants in `CLAUDE.md` section 5 still hold, except the parts the bullets
above replace (tenants, passkeys, API keys). In particular: proposals are the only
door into the library (a database trigger refuses other writes; the approval path
sets the door the way Django did), four eyes with a step-up on approvals, nothing
overwritten, append-only ledgers, every write with its audit and outbox row in the
same transaction through `Auditor.Record`, AI output labelled until a person
confirms it, kinds-only enums and vocabulary rows, keys and kinds in the API and
never a phrase, and no tenant content in a log.

## 2. Where things are

- Behaviour to port: `backend/apps/<app>/` — `app.md` first, then `api.py`
  (routes, gates), `schemas.py` (contracts), `logic.py` and the other modules
  (rules), `tasks.py` (jobs), and `tests_scenarios.py` (what must stay true).
- The contract: `/openapi.json` at the repository root (operationId, tags, schemas).
- The database: `backend-dotnet/db/migrations/0001..0003`. Entities are scaffolded in
  `src/ComplianceWatch.Api/Data/` (`AppDb`, `Entities/`). The `action` table's
  entity is `CaseAction`. Queries are no-tracking by default; use `.AsTracking()`
  for a row you change.
- The mechanics: `src/ComplianceWatch.Api/Platform/` — read `Auth/Caller.cs`,
  `Auth/Gates.cs`, `Auth/Permissions.cs`, `Audit/Auditor.cs`, `Http/Problems.cs`,
  `Http/Paging.cs`, `Http/Pipeline.cs`, `Jobs/Worker.cs`, `Adapters/Adapters.cs`,
  `Modules.cs` and `Settings.cs`.
- The reference module: `src/ComplianceWatch.Api/Modules/Feedback/Feedback.cs` and
  its tests `tests/ComplianceWatch.Tests/FeedbackTests.cs`. Copy its shape.

## 3. How a module is written

- One folder per module: `src/ComplianceWatch.Api/Modules/<Name>/`. Split files as
  the size asks: `Contracts.cs` (records with `[Description]` on the record and on
  every property, value sets spelled out, limits stated in the sentence),
  `<Topic>Logic.cs` (all rules), `<Name>Module.cs` (the `IModule` class: services
  and routes, gates only, no rules). Modules are found by reflection: you edit no
  shared file to add one.
- Every route carries exactly one gate: `.RequirePermission(...)`,
  `.RequireScope(...)`, `.RequirePerson()` or `.Ungated(UngatedReason.X)` with the reason in the description,
  plus `.RequireStepUp()` where Django had `@requires_step_up`. A test fails if a
  route has none. Every route has `.WithName`, `.WithSummary`, `.WithDescription`
  (name the error codes it can return) and `.WithTags`.
- Writes: the `/api/v1` group opens one transaction per non-GET request and commits
  only below status 400 (`WriteTransactionFilter`). Call
  `auditor.Record(new AuditEntry(...), ct)` for every write, with the same `action`
  and `topic` strings as Django, so outbox consumers keep working. A background job
  opens its own transaction with `db.InTransaction(...)`.
- Typed contract: every success response carries its schema. Return the record (or a
  Task of it) or use `TypedResults` (for example `TypedResults.Created((string?)null,
  value)`), never the untyped `Results.X`; for an `IResult` add `.Produces<T>(status)`.
  An optional request field gets a constructor default (`string? PagePath = null`) so
  OpenAPI does not mark it required. The committed `backend-dotnet/openapi.json` is
  checked by a test; `generate-types-seb.sh` rewrites it and the frontend's types.
- Shared references: `VocabRef`, `NamedRef` and `AgentRef` live once in
  `Modules/SharedRefs.cs`; use them, never redefine them. A test fails when two modules
  define a public type of the same name, because OpenAPI would publish one schema for both.
- Errors: throw `ProblemException`. Use `Problems.Of(code, detail)` for a code in
  `Problems.StatusByCode` (unknown codes give 422), `Problems.NotFound()`,
  `Problems.Invalid(field, code, detail)`, or `new ProblemException(status, code,
  detail)` for any other status. Do not edit `StatusByCode`.
- Versioned records: `IfMatch.Required(http)` and `IfMatch.Check(expected, row.Version)`.
- Paging: `Paging.Validate(settings, limit, offset)` and `.ToPage(page, ct)`.
- Settings: Django settings your app reads become properties. Do not edit
  `Platform/Settings.cs`; add a small `<Name>Settings` class in your module that
  reads the same environment variable names with the same defaults and bounds, and
  register it as a singleton.
- Another module's tables: read them through `AppDb` when you need to. Write them
  only where the Django code did so in the same transaction, and then do it the same
  way Django did. Talk to other modules through outbox topics, as Django did.
- `/me` counts: implement `IMeCounter` (see `Modules/Me/Me.cs`) and register it if
  your app added counts to `/me` in Django.
- Raw SQL is fine where EF cannot express a query (full-text, pgvector distance,
  recursive CTEs). Use parameters, never string concatenation of input.

## 4. Schema changes

Do not edit `0001` to `0003`, `Data/AppDb.cs` or a scaffolded entity. If the port
needs a schema change (it should rarely), add a plain SQL file in the range you were
given (for example `0110_library_private_index.sql`) and map anything new in a
module-local `DbContext`-free way (raw SQL) or ask for a re-scaffold in your report.

## 5. Tests

- One xUnit test per `@integration` scenario in the app's `app.md` that still
  applies to the SEB edition, named `<ID>_<what it proves>` (for example
  `INV_S3_an_obligation_states_the_duty_and_its_facets`), in
  `tests/ComplianceWatch.Tests/<Name>Tests.cs`, plus tests for the rule branches
  that guard an invariant (four eyes, step-up, library door, stale write,
  permission refusals). A scenario the edition drops carries the line
  `Not in the SEB edition: SPEC <section>.` below its heading in `app.md`. If
  SPEC drops one that `app.md` does not mark, mark it and say so in your report.
- `python backend-dotnet/scripts/requirements_coverage_seb.py` checks this. A
  scenario that applies needs a test whose name starts with its ID (`ID_S3_...`,
  `CAS_S9_and_S10_...`, `REG_S12_to_REG_S15_...`) or a line in
  `backend-dotnet/requirements-coverage.allow`. When you write the test, delete
  the line: the gate fails on a line whose scenario has a test.
- Use the assembly fixture `TestApp` (`app.Person("compliance_officer")`,
  `person.StepUp()`, `app.Db(...)`, `WithIfMatch`). Tests run against a real
  PostgreSQL 16 with pgvector on the mock adapters. Never mock the database.
- Build and test (from `backend-dotnet/`):

  ```bash
  export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
  dotnet build -v q && dotnet test --no-build
  ```

  The build treats warnings as errors. PostgreSQL runs on localhost:5432 with the
  roles of `infra/db/init.sql` and the superuser `postgres`/`postgres-dev-only`; if
  it is down, start it with `service postgresql start`.

## 6. When you finish

Commit on your branch with a plain-English message (the why, the requirement IDs,
what now happens, what you did not port and why; no model or tool names). Report:
the routes you ported (count and any you dropped with the reason), the scenarios
covered and those no longer applying, any change you made outside your module
folder and your test file, and anything you could not finish.
