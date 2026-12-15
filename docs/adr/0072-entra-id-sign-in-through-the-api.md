# ADR 0072 — People sign in with Entra ID through the API, and step up with an authentication context

**Date:** 2026-12-15 · **Status:** accepted (Alex, in chat, 2026-12-15: "User auth should be via Entra ID / federation"; D-151, D-154, `docs/seb/SPEC.md` sections 4 and 5; supersedes ADRs 0002, 0003 and 0006 and D-136 for the SEB edition)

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
   System roles are Entra ID app roles (`ComplianceWatch.<role key>`), read at every
   sign-in and written with an audit row; a token with no app role of the app is refused.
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
- Removing a person in Entra ID stops new sign-ins; open sessions end at the idle limit
  unless an admin deactivates the person (O-05).
