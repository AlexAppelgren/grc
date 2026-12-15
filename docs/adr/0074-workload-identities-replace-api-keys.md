# ADR 0074 — Workload identities replace API keys and personal access tokens

**Date:** 2026-12-15 · **Status:** accepted by default (follows from Alex's decisions of 2026-12-15 on Entra ID and Agent Platform; D-152, `docs/seb/SPEC.md` section 4.2; supersedes ID-10's keys and ACC-03's credentials for the SEB edition)

## Context

Agents and integrations call the multi-bank product with scoped API keys, shown once and
stored hashed; a member can mint a personal access token. Inside SEB's cloud every caller
already has a workload identity: an agent on Agent Runtime has a Google service account,
and an SEB application has an Entra ID app registration.

## Decision

1. A **machine principal** row names a caller by issuer (`google` or `entra`) and subject
   (the service account email or the application id), with its scopes, its agent or agent
   access entry, and its last use. The API verifies the token (Google ID token for
   `MACHINE_AUDIENCE`, or Entra ID token for the API's audience) and loads the row.
2. Scopes and gates are those of the API keys they replace. An agent access principal holds
   read scopes only (a check constraint). No scope reaches a library row.
3. A person's own Entra ID delegated token acts as that person, reads only and never steps
   up. It replaces the personal access token.
4. Registering and revoking a principal needs `agents.manage` or `agent_access.manage`, a
   step-up and an audit row.

## Consequences

- There is no secret to show, hash, rotate or leak in the app.
- `api_key_id` columns become `machine_principal_id`; the key tables and routes go.
- Four eyes between the proposing and the confirming agent rests on two different service
  accounts and two different principal rows.
