---
name: seb-change
description: Make a change in the SEB edition's .NET backend the way the project requires (port a Django rule, add or change a route, a job, a migration or a test). Use it for any code change under backend-dotnet/.
---

# A change in the .NET backend

1. Read the spec before the code: the `backend/apps/<app>/app.md` of the module, the section of `docs/seb/SPEC.md` that amends it, and `backend-dotnet/PORTING.md`. The Django app in `backend/apps/<app>/` is the reference for a rule that the port must keep.
2. Find the place. A module is `backend-dotnet/src/ComplianceWatch.Api/Modules/<Module>/` and implements `IModule`. Shared mechanics are in `Platform/` (Auth, Http, Jobs, Db, Adapters, Audit).
3. Write the least code that solves it. Keep these, always:
   - Every write calls `Auditor.Record` in the same transaction.
   - Every route carries `RequirePermission`, `RequirePerson`, `RequireStepUp` where Django had a step-up, or `Ungated(reason)`.
   - A library row changes only through an approved proposal. The approver is never the proposer.
   - Refusals are `Problems.Of(code, detail)`; the client branches on `code`.
   - An agent's write names its open run, and the run is the caller's by `AgentsCore.Owns`.
   - A threshold is a setting in `Platform/Settings.cs` with an environment override.
   - SEB content never reaches a log line. Use `LogSafe.OneLine` for a request value in a log.
4. Schema changes are plain SQL files in `backend-dotnet/db/migrations/NNNN_name.sql`, applied in file-name order. A file never changes after it is merged; add a new one.
5. Background work is an `IScheduledJob` (an interval) or an `IOutboxHandler` (a topic). A job opens its own transaction.
6. Test it against the real PostgreSQL through `TestApp`. Name the test by the scenario it proves: `<PREFIX>_S<n>_<what it proves>` (the IDs are the `###` headings of the app.md). A behaviour with no scenario gets a scenario first.
7. The contract is Django's: same paths, field names, status codes and problem codes. After a route or schema change run `bash generate-types-seb.sh` and commit both generated files. A deliberate difference goes in `backend-dotnet/contract-parity.allow` with its reason.
8. Run the gates (`seb-gates` skill). Update the app.md status and the requirements-coverage allow file when a scenario gets its test.
9. Commit with a plain-English headline from the user's or the system's point of view, and a body with the why, the requirement IDs, what now happens and what was not done. No model or tool names.

Stop and ask the owner before a change that weakens an invariant of `CLAUDE.md` section 5.
