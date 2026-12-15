# ADR 0072 — People sign in with Entra ID through the API, and step up with an authentication context

**Date:** 2026-12-15 · **Status:** accepted (Alex, in chat, 2026-12-15: "User auth should be via Entra ID / federation"; D-151, D-154, `docs/seb/SPEC.md` sections 4 and 5; supersedes ADRs 0002, 0003 and 0006 and D-136 for the SEB edition; amends ADR 0067 and D-122 for the SEB edition, see the amendment at the end)

## Context

The multi-bank product signs people in with passkeys only, enrols them with a one-time
emailed code and steps up with a fresh passkey assertion. SEB's people already have Entra ID
accounts with SEB's MFA and Conditional Access policies, and SEB assigns access centrally.

## Decision

1. **The API is the backend for frontend.** It runs the OpenID Connect code flow with PKCE
   against SEB's Entra ID tenant, keeps the session on the server (`user_session`, idle and
   absolute limits as settings) and gives the browser one HttpOnly, Secure, host-only cookie.
   No token reaches the browser's script.
2. **No secret where avoidable.** The API proves itself to Entra ID with a federated
   credential: a Google ID token of its service account (audience
   `api://AzureADTokenExchange`). A client secret in Secret Manager is the fallback.
3. **Just-in-time people, roles from Entra ID.** The first sign-in creates the person.
   A person is found by the Entra ID object id (`oid`) and by nothing else. System roles
   are Entra ID app roles (`ComplianceWatch.<role key>`), read at every sign-in and written
   with an audit row; a token with no app role of the app is refused, and the refusal
   removes the person's Entra-mapped roles and ends their open sessions.
   The seven system roles of PRD section 6 are active again (the single-role mode of D-136
   ends).
4. **Step-up is a fresh Entra ID sign-in under a Conditional Access authentication
   context** (`STEP_UP_AUTH_CONTEXT`), requested with `prompt=login`, `max_age=0` and a
   claims request, checked in `acrs` and `auth_time`, kept as a `step_up_event` row and
   named on the audit row. It is valid for `STEP_UP_FRESHNESS_MINUTES`.
5. **Data-protection keys** that encrypt the session cookie live in the database, wrapped by
   a Cloud KMS key in production.

## Consequences

- Passkeys, emailed codes, invitations, device links and recovery leave the app; Entra ID
  owns credentials and recovery.
- The step-up's strength is SEB's Conditional Access policy for the context, which SEB
  must configure (O-04).
- Removing a person in Entra ID stops new sign-ins. A sign-in or a step-up whose token
  names no app role ends every open session of the person. A session that nobody touches
  ends at its idle or absolute limit unless an admin deactivates the person (O-05).

**Amended 2026-12-15.** The review of the edition
(`docs/reviews/SEB_EDITION_REVIEW_2026-12-15.md`) changed four details of this decision,
and `docs/seb/SPEC.md` section 4.1 states them in full. A person is found by the object
id only, and an address never links a sign-in to an existing row. A sign-in or a step-up
whose token names no app role deletes the person's Entra-mapped roles and ends all their
sessions, each with an audit row. A step-up sets the roles from the token again. The
organisation may set its own idle and absolute limits inside the platform's bounds.
This ADR also amends ADR 0067 and D-122 for the SEB edition, which it did not say before.
Those two keep a session in exactly one zone and switch between a bank and the console
with a new session behind a passkey (`POST /me/context`). The SEB edition has one
organisation, no passkey and no `/me/context`: one sign-in gives one session, and that
session holds the permissions of the person's organisation roles and of their library
team roles together (`CallerLoader.Person`). A route still asks for a permission, so a
person without a library team role holds no library team permission, and the library
still changes only through an approved proposal. Alex has not confirmed this in words;
`docs/TODO_FOR_alex.md` asks.
