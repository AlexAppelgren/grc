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
4. Registering and revoking an agent's principal needs `agents.manage`, a step-up and an
   audit row, and for an agent of the library team also `agent_definitions.manage`.
   Registering and revoking an agent access principal needs `agent_access.manage`, a
   step-up and an audit row.

## Consequences

- There is no secret to show, hash, rotate or leak in the app.
- `api_key_id` becomes `machine_principal_id` on `agent_run`, `agent_access_call` and
  `login_event`; the key tables and routes go. The columns that name who proposed,
  reviewed, suggested or confirmed (`proposed_by_api_key_id` and the like on `proposal`,
  `change_obligation`, `change_term` and `regulatory_change`) keep their names and hold a
  machine principal's id.
- Four eyes between the proposing and the confirming agent rests on two different service
  accounts and two different principal rows.

**Amended 2026-12-15.** The review of the edition
(`docs/reviews/SEB_EDITION_REVIEW_2026-12-15.md`) changed these details, and
`docs/seb/SPEC.md` section 4.2 states them in full. Revoking a principal now needs a
step-up as registering does, and the principal of a library team agent needs
`agent_definitions.manage` besides `agents.manage`. A person never approves or rejects a
proposal that a principal they registered filed, so the registrar of the library agents
is not their reviewer. An Entra ID application is named by `azp`, or else `appid`. The
API accepts the audience `ENTRA_API_AUDIENCE` and, for the form `api://<id>`, the id
inside it; the sign-in client's id alone is not an audience. A person's token is known by
its `scp` claim. It counts an Entra-mapped role only while its `roles` claim names it, is
refused when the claim names no role of the app, and gets 403 `read_only_credential` on
every method but GET and HEAD. A principal works only under a run that it owns. Open:
scope-researcher's principal needs `agent-runs:write` to log its model calls, which also
lets it change its own run (`docs/TODO_FOR_alex.md`).
