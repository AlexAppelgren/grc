# ADR 0071 — The SEB edition serves one organisation, on a schema derived from the multi-bank one

**Date:** 2026-12-15 · **Status:** accepted (Alex, in chat, 2026-12-15: "I want now to change this so its only for SEB company and run inside of SEB env"; D-150, `docs/seb/SPEC.md` sections 2 and 6; answers D-01 for this edition; amends ADRs 0001, 0022 and 0024 for the SEB edition only)

## Context

D-01 made Compliance Watch a multi-tenant product: one shared library, many banks, each
bank's rows under forced row-level security. The SEB edition runs inside SEB's own cloud
project for SEB alone. Keeping tenants would leave a tenant column on 120 tables, a policy on
each, a tenant switch on screen and an exit path that no one can use.

## Decision

1. **One organisation.** The `tenant` table becomes `organisation` with one row. Every
   `tenant_id` column and every row-level security policy is removed. `owner_tenant_id` on a
   library-zone row ("a bank's own record") becomes `private boolean`.
2. **The schema is derived, not redesigned.** `backend-dotnet/db/tools/derive_baseline.py`
   migrates a fresh database with the Django migrations and the reference seed, then removes
   the tenant columns and tables in one scripted pass and dumps the result as
   `0001_baseline.sql` and `0002_reference_data.sql`. Every check constraint, trigger (the
   library door, the append-only ledgers, four eyes) and reference row carries over as the
   Django schema had it.
3. **The guards stay.** The app's role `cw_app` owns no table, and the API refuses to boot on a
   role that is a superuser, has BYPASSRLS or owns a table. Access is decided per route by a
   permission or scope; a test fails when a route has no gate.
4. **Identifier names stay.** Tables, API paths and permission keys that say tenant keep the
   word; in the SEB edition it means SEB.

## Consequences

- The isolation proof per route (NFR-01) becomes a gate proof per route.
- A second organisation would need a new decision; the derive script shows which columns
  went.
- The multi-bank product on Railway is unaffected; this edition lives in `backend-dotnet/`.
