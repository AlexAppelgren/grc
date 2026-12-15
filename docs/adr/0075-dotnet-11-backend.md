# ADR 0075 — The SEB edition's backend is .NET 11, on the same API contract

**Date:** 2026-12-15 · **Status:** accepted (Alex, in chat, 2026-12-15: "change it so that the backend is in .net 11"; D-155, `docs/seb/SPEC.md` sections 7 and 12; supersedes ADRs 0017 and 0019's backend rows for the SEB edition)

## Context

The backend is Django with django-ninja. SEB wants it in .NET 11, which became generally
available on 2026-11-10 (11.0.1 is current, supported to 2028-11-14).

## Decision

1. **One ASP.NET Core minimal-API project**, `backend-dotnet/src/ComplianceWatch.Api`, with
   EF Core 11 and Npgsql (pgvector through `Pgvector.EntityFrameworkCore`). Modules under
   `Modules/<Name>/` register their own services and routes. Central package management with
   exact pins and transitive pinning; warnings are errors; the recommended analysers run.
2. **Plain SQL migrations** in `db/migrations/`, applied in order under an advisory lock by
   the `migrate` command and recorded in `schema_migration`. Entities are scaffolded from
   the database, so the database stays the source of truth.
3. **The same contract.** Paths, methods, fields, codes and pages stay; record names and
   operation ids follow the Django schema, so the generated TypeScript types keep their names.
4. **The same mechanics:** a gate on every route (tested), `Auditor.Record` in the request
   transaction, RFC 9457 problems with `code`, `If-Match`, `Server-Timing`, the database role
   guard.
5. **Tests** with xUnit v3 on Microsoft.Testing.Platform against a real PostgreSQL 16 with
   pgvector, never a mocked database; one test per `@integration` scenario.

## Consequences

- The port runs module by module (`backend-dotnet/PORTING.md`); Django stays until the .NET
  backend passes the whole suite, then leaves the SEB edition.
- The Python gates (ruff, mypy, Django coverage) do not apply to `backend-dotnet/`; the .NET
  build, its analysers and its tests do, in `.github/workflows/dotnet.yml`.
