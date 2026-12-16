# identity — Identity and access

> **App spec.** Source: `PRD.md` Module ID (ID-01–ID-13, AC-ID1–AC-ID3), journey J-1,
> `docs/inputs/INPUT_DELTAS.md` §2, playbook 4.2.
> The PRD is the source of truth; on any conflict the PRD wins. Update this
> file whenever the PRD version bumps or a feature lands.

## 1. Business / user context

A bank's compliance team must be able to say who signed off what, and prove
that nobody could have done it with a stolen password. So nobody has a
password. A person joins by invitation, proves the email once with a code,
enrols a passkey, and from then on the passkey is the only way in. The
emailed code stops working for that account the moment the first passkey is
stored, because otherwise email would be the real authenticator.

Sensitive actions (sign-off, approvals, footprint changes, exports, key
creation, role and security changes, re-enrolment) ask for a fresh passkey
assertion, and the audit event keeps a reference to it. Permissions are
constants in code; roles are rows the tenant composes from them, so nothing in
the product branches on a role name. Agents and integrations use scoped API
keys, and no scope reaches the library. PRD 0.4 (D-62, ADR 0054) adds one
platform-only scope, `proposals:review`: a key bound to an agent definition may
read the proposal queue and approve, correct or reject, which still writes the
library only through an approved proposal. A key can never step up, so the
four-eyes check constraint, not a passkey, is what stands behind an agent's
approval.

One account may be a bank's member and platform staff (D-122, ADR 0067, Alex
2026-11-08; it supersedes hardening H13's separate accounts). A session is still in one
zone and holds that zone's grants only; signing in lands in the oldest membership, and
moving to the console or another bank is a new session behind a fresh passkey step-up
(`POST /me/context`), listed in `GET /me` as `contexts`. The bank sees it: its member
list marks platform staff, and a platform grant is audited in each of their banks. A
person who already holds a passkey and is invited into a bank joins it signed in, behind a
step-up (`POST /me/invitations/accept`), since the emailed code never opens for them.

Deliberately simplified for R1: no self-service recovery of any kind (an admin
re-issues enrolment), no SSO or SCIM (R3, and they never add a password), and
credential and session policies are fixed defaults until R2 makes them tenant
settings.

When SSO arrives in R3 it proves who a person is and nothing more (D-58, ADR
0051): for an address on a bank's verified domain the identity provider replaces
the emailed code at enrolment and re-enrolment, and with enforcement on it is
asked again at every sign-in, after the passkey. There is no sign-in that starts
at the provider, and SSO never recovers a passkey or replaces step-up. A
stricter credential policy (D-55, ADR 0048) binds new registrations at once and
existing passkeys from a notice date the admin sets, so a bank can tighten
without locking itself out.

PRD 0.5 (D-77, ADR 0056) adds a second kind of credential on the same table. A
`service` key is bound to an agent access entry (`api_key.agent_access`) and acts
as it. A `personal` access token is minted by a member holding the new permission
`tokens.create`, from an authenticated session behind a passkey step-up, and
**acts as that person**, never exceeding their permissions. One table means one
hashing path, one revocation path and one security log. A personal token does not
break "a passkey is the only way in", because the passkey is how the person got
in to mint it, but that only holds while it is fenced: it cannot open a UI
session, it cannot step up and so refuses every step-up action, it must carry an
expiry, and it is revoked on the next request when the person is deactivated,
loses their membership or loses the permission its scope depends on. The scope
`tenant:read`, declared since chunk 1 and gated on no route, becomes the scope
that reaches a tenant's register decisions and nothing else; its published
description, which still sets it aside for reading the bank's own profile, changes
when chunk 11 first gates a route with it.

The SEB edition (`docs/seb/SPEC.md` section 4, D-151, D-152, ADRs 0072 and 0074) replaces
most of the above. SEB is the only organisation, and Entra ID is the only way in: the app
holds no password, passkey, emailed code or invitation. A person becomes a member at their
first Entra ID sign-in, and at every sign-in their system roles become exactly the app roles
SEB assigned them in Entra ID. The session lives on the server in `user_session`. A step-up
is a fresh Entra ID sign-in under a Conditional Access authentication context, stored as a
`step_up_event`. Agents and integrations hold no key: a machine principal names the Google
service account or the Entra application whose tokens the API accepts, with scopes, and no
scope reaches the library. A person's own Entra ID token from a tool acts as that person and
never steps up. Section 2 marks each requirement for this edition, and ID-S42 to ID-S51 are
its scenarios. The code is `backend-dotnet/src/ComplianceWatch.Api/Platform/Auth/`.

## 2. Requirements

Priority: MoSCoW (PRD §6). Status: `pending` | `in_progress` | `built` | `verified`.

| ID | Requirement (condensed; full text in PRD) | Priority | Release | Status | SEB edition |
|----|----|----|----|----|----|
| ID-01 | Invitation only, roles set at invite | M | R1 | built | changed (SPEC 4.3) |
| ID-02 | First sign-in by one-time emailed code straight into passkey enrolment; the enrolment session can do nothing else | M | R1 | built | changed (SPEC 4.3) |
| ID-03 | After the first passkey, passkey only; the code stops working for that account; no password anywhere | M | R1 | built | changed (SPEC 4.3) |
| ID-04 | Users manage passkeys (add, rename, remove, never the last) and see and revoke sessions; a device that holds no passkey is let in by its code and a passkey on another device, then adds its own (D-135) | M | R1 | built | changed (SPEC 4.3) |
| ID-05 | Recovery: tenant admin re-issues enrolment behind step-up, audited, with notices; the last admin goes through platform support with an out-of-band check | M | R1 | built | removed (SPEC 4.3) |
| ID-06 | Step-up by fresh passkey assertion on the sensitive actions of playbook 4.2, recorded on the audit event | M | R1 | built | changed (SPEC 4.3) |
| ID-07 | Tenant credential policy: synced passkeys allowed, or attested device-bound authenticators required. It binds new registrations at once and existing passkeys from the admin's notice date; loosening applies at once (D-55) | S | after R2 (D-100) | pending | removed (SPEC 4.3) |
| ID-08 | Tenant session policy: idle and absolute limits within platform maximums | S | R2 | built | kept |
| ID-09 | Permissions are code, roles are rows: seeded system roles plus tenant-defined roles; a tenant always keeps one admin | M | R1 | built | kept |
| ID-10 | Scoped API keys for agents and integrations, shown once, stored hashed, revocable, with last use. A bank's key holds reads and `proposals:write` only; a key bound to one of the platform's agents is minted in the console and alone holds the watch writes and `proposals:review` (D-61, D-62) | M | R1 | built | changed (SPEC 4.3) |
| ID-11 | Security log of sign-ins, failures, enrolments, recoveries and key use | M | R1 | built | kept |
| ID-12 | SSO (OIDC, SAML), verified domains and SCIM as a tenant option. SSO proves identity and never opens a session on its own; with enforcement on it is asked after the passkey at every sign-in (D-58) | C | R3 | pending | changed (SPEC 4.3) |
| ID-13 | Optional IP allow-list per tenant | C | R3 | pending | removed (SPEC 4.3) |
| ACC-03 | Two credential kinds on one table: a service key bound to an agent access entry, and a personal access token minted under `tokens.create` behind a step-up that acts as the person. Both shown once, hashed, expiring, revocable, with a last use and a security log row. A token cannot open a session or step up, and dies with the person | M | R2 | built | changed (SPEC 4.2) |

## 3. Acceptance criteria (from PRD, condensed)

- **AC-ID1** A user who already holds a passkey requests a code: the response is
  indistinguishable from any other code request and no email is sent.
- **AC-ID2** The enrolment session receives 403 on every route except the passkey
  registration ceremony and `GET /me`.
- **AC-ID3** A sensitive action without a fresh assertion answers 403
  `step_up_required`; the audit event of a completed one references the assertion.
- **Mechanics from playbook 4.2 (defaults, all read from settings):** invite token
  single use, stored hashed, 72 h. Code six digits, single use, 10 minutes, stored
  hashed, 5 attempts, rate limited per address and per IP, compared in constant
  time. Session: short-lived access token in memory, rotating refresh token in an
  `HttpOnly`, `Secure`, `SameSite=Strict` cookie scoped to the auth path, replay
  grace window, a `user_session` row behind every refresh. Idle 30 min and
  absolute 12 h by default (D-06). Credential fields stored: credential id, public
  key, sign count, transports, AAGUID, backup-eligible and backup-state flags,
  nickname, created, last used.

## 4. Test scenarios (Gherkin)

Integration scenarios live in `tests_scenarios.py`; E2E scenarios in
`frontend/tests/e2e/identity.journey.spec.ts`. Each test carries its scenario ID.
Stubs stay skipped until the feature lands; never delete a scenario without
updating this file.

ID-S42 to ID-S51 belong to the SEB edition and are not built in Django. Their tests are
xUnit tests named by the same IDs in `backend-dotnet/tests/ComplianceWatch.Tests/`, their
journeys are in `frontend/tests/e2e/seb-identity.journey.spec.ts`, and `tests_scenarios.py`
holds a skipped stub for each.

### ID-S1 — An invitation carries roles and a single-use token that expires `@integration` (ID-01)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a tenant admin with members.manage
When they invite "anna@bank.example" with the roles "Compliance officer" and "Reader"
Then an invitation row exists with those role keys and a hashed token
And the plain token appears only in the emailed link
And opening the link after 72 hours (a setting) answers 410 with code "invitation_expired"
And opening a consumed link answers 410 as well
```

### ID-S2 — Opening the invitation sends a six-digit code within its limits `@integration` (ID-02)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a valid invitation link
When the invitee opens it
Then one six-digit code is sent to the invited address through the mailer adapter
And the code is stored hashed with a 10 minute expiry and 5 allowed attempts (settings)
And the invitee verifies with the link's token and the code alone, both in the request body, and holds an enrolment session
And a code issued for any other address does not verify with that token
And a sixth request for the same address within the window answers 429
```

### ID-S3 — A wrong code is refused and locks after five attempts `@integration` (ID-02)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a pending code for "anna@bank.example"
When five wrong codes are submitted
Then each answers 400 with code "invalid_code" in constant time
And the sixth submission, even with the right code, answers 400 "code_locked"
And a security log row records the failures
```

### ID-S4 — The enrolment session reaches only passkey registration and GET /me `@integration` `@e2e` (ID-02, AC-ID2)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given Anna has verified her code and holds an enrolment session
When she calls the passkey registration options and verify endpoints
Then both answer 200
When she calls GET /me
Then it answers 200 with "enrolmentPending" true
When she calls any other route, for example GET /watch/changes
Then it answers 403 with code "enrolment_only"
```

### ID-S5 — The first passkey activates the account and asks for a second one `@integration` `@e2e` (ID-02, ID-03)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given Anna holds an enrolment session and registers a passkey with user verification
And she is not asked to name it
When the registration verifies
Then a webauthn_credential row stores credential id, public key, sign count, transports, AAGUID, backup flags, nickname, created and last used
And the nickname is derived, not supplied: the authenticator's name from its AAGUID, else the browser and platform ("Chrome on Windows"), else the transport ("Security key", "Phone", "Passkey")
And the confirmation shows that name
And her account becomes active and the enrolment session is replaced by a normal session
And the screen prompts her to add a second passkey, which she may skip
```

### ID-S6 — A code request for an enrolled account looks normal and sends nothing `@integration` `@e2e` (ID-03, AC-ID1)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given Anna holds a passkey
When anyone requests a code for "anna@bank.example"
Then the response status, body and timing match a request for an unknown address
And the mailer adapter sent nothing
And the security log records "code_refused_enrolled"
```

### ID-S7 — No password exists anywhere `@integration` (ID-03)
```gherkin
Given the running application
Then no user row holds a usable password hash
And no route accepts a password field
And the structural guard fails the build if either becomes false
```

### ID-S8 — Passkey sign-in issues a session `@integration` `@e2e` (ID-03)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given Anna holds a passkey
When she signs in through the passkey ceremony on the sign-in page
Then the response carries a short-lived access token in the body
And a rotating refresh token in an HttpOnly, Secure, SameSite=Strict cookie scoped to the auth path
And a user_session row exists for the sign-in
And the security log records "signin_passkey"
```

### ID-S9 — Refresh rotates and a replayed refresh is refused after the grace window `@integration` (ID-03)
Not in the SEB edition: SPEC 7.
```gherkin
Given Anna holds a refresh cookie
When she refreshes
Then a new refresh token is issued and the old one is retired
When the old token is presented again inside the grace window (a setting)
Then the refresh succeeds without issuing a third token
When the old token is presented again after the grace window
Then it answers 401 and the whole session is revoked
```

### ID-S10 — A user adds and renames passkeys and can never remove the last one `@integration` `@e2e` (ID-04)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given Anna enrolled a passkey from Chrome on Windows, named "Chrome on Windows"
When she adds a second passkey from the same browser without naming it
Then it is named "Chrome on Windows (2)", because a derived name is unique per person
And "My passkeys" lists both with created and last used
When she renames "Chrome on Windows (2)" to "Work phone"
Then the nickname changes and nothing else does
When she removes "Chrome on Windows"
Then it is gone
When she tries to remove "Work phone"
Then the request answers 409 with code "last_passkey"
```

### ID-S11 — A user sees and revokes their sessions `@integration` `@e2e` (ID-04)
SEB edition reads: The person lists their sessions and ends the other one. That device's next request answers 401, because there is no refresh call.
```gherkin
Given Anna is signed in on two devices
When she opens "My sessions"
Then both sessions are listed with device, created and last seen
When she revokes the other device
Then the next refresh on that device answers 401
```

### ID-S12 — A tenant admin re-issues enrolment behind step-up `@integration` `@e2e` (ID-05)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given Anna lost every passkey
And an admin with members.manage and a fresh step-up assertion
When the admin re-issues enrolment for Anna
Then every session of Anna is revoked and her passkeys are retired
And a new invitation code path opens for her address
And Anna and the other admins are notified
And the audit event records the admin, Anna and the step-up assertion reference
```

### ID-S13 — The last admin recovers through platform support `@integration` (ID-05)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a tenant whose only admin lost every passkey
When platform support re-issues enrolment after an out-of-band check
Then the action is written to the support access log with the check recorded
And a support access grant visible to the tenant covers the action
And the re-issued enrolment prompts for a second passkey
```

### ID-S14 — A sensitive action without a fresh assertion answers step_up_required `@integration` `@e2e` (ID-06, AC-ID3)
SEB edition reads: The screen opens the Entra ID step-up and retries after a fresh sign-in under the authentication context.
```gherkin
Given an approver signed in an hour ago without a step-up
When they approve a case sign-off
Then the response is 403 with code "step_up_required"
And the screen opens the passkey prompt and retries after a successful assertion
```

### ID-S15 — A completed sensitive action references its assertion on the audit event `@integration` (ID-06, AC-ID3)
SEB edition reads: The approver holds an Entra ID step-up younger than the window. The audit event carries `step_up_event_id`, which points at that step-up.
```gherkin
Given an approver with a step-up assertion younger than the step-up window (a setting)
When they approve a case sign-off
Then the response is 200
And the audit event carries step_up_assertion_id pointing at that assertion
```

### ID-S16 — A tenant can require attested device-bound authenticators `@integration` (ID-07)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a tenant whose credential policy is "device-bound from the allow-list"
When a user registers a synced passkey whose AAGUID is not on the list
Then the registration answers 422 with code "credential_policy"
When a user registers an attested authenticator whose AAGUID is on the list
Then it succeeds
```

### ID-S17 — Session limits are tenant policy within platform maximums `@integration` (ID-08)
SEB edition reads: The limits are the organisation's policy, changed with a fresh Entra ID step-up and held within the platform maximums. An idle session's next request answers 401.
```gherkin
Given a tenant whose session policy is idle 15 minutes and absolute 8 hours
When a session is idle for 16 minutes
Then the next refresh answers 401
When an admin sets an absolute limit above the platform maximum (a setting)
Then the request answers 422 with code "above_platform_maximum"
```

### ID-S18 — Permissions are code and roles are rows `@integration` `@e2e` (ID-09)
```gherkin
Given the seeded system roles from PRD section 6
When an admin creates the role "Legal reviewer" from cases.read and cases.contribute
Then a role row exists holding those permission constants
And a member holding it can save assessment input and cannot triage
And no endpoint or component compares a role name
```

### ID-S19 — A tenant always keeps one admin `@integration` (ID-09)
SEB edition reads: The organisation always keeps one member who holds members.manage: removing that member's custom admin role in the app, or deactivating the member, answers 409 `last_admin`. SPEC does not say what happens when Entra ID takes the role from the last administrator.
```gherkin
Given a tenant with exactly one member holding members.manage
When that member's admin role is removed or the member is deactivated
Then the request answers 409 with code "last_admin"
```

### ID-S20 — An API key is shown once, stored hashed and revocable `@integration` `@e2e` (ID-10)
SEB edition reads: No key exists: a holder of agents.manage or agent_access.manage registers a machine principal (a Google service account or an Entra ID application) with a fresh Entra ID step-up, and the row stores the identity, its scopes and its last use, and no secret. A scope the kind may not hold is refused at registration, a revoked principal's next call answers 401, and the security log records `principal_registered` and `principal_revoked`.
```gherkin
Given an admin with integrations.manage and a fresh step-up assertion
When they create a key with the scopes "library:read" and "proposals:write"
Then the plain key appears in that one response and nowhere else
And the row stores a hash, the scopes, created and an empty last used
When the key is used
Then last used updates
When the key is revoked
Then the next call with it answers 401
When they ask for "agent-runs:write", "sources:write" or "changes:write"
Then the request answers 422 with code "unknown_key" naming the scopes a bank's key may hold
And a bank's key that already holds one works without it, and the security log records "key_scopes_withheld"
Given a platform admin with agent_definitions.manage and a fresh step-up assertion
When they read the platform's agent definitions
Then each is listed by key, with its identifier, its version and whether it is released
When they create a key bound to one of them, with scopes that may include "proposals:review"
Then the plain key appears in that one response and nowhere else
And the row stores its hash, no tenant and the agent
And the audit event references the step-up assertion
And the security log records "key_created", "key_used" and "key_revoked" for it
When the key is revoked
Then the next call with it answers 401
```

### ID-S21 — No API key scope allows a library edit `@integration` (ID-10, AC-PRO1)
SEB edition reads: No machine principal scope allows a library edit. A principal that holds every scope gets 403 on a direct write to an instrument, provision or obligation, or finds no such route, and the only library-bound write it can make is a proposal.
```gherkin
Given a platform key bound to an agent, holding every scope that exists
And a bank's key holding every scope a bank's key may hold
When either writes to an instrument, provision or obligation route directly
Then every such route answers 403 or does not exist
And the only library-bound write it can make is a proposal
```

### ID-S22 — The security log records sign-ins, failures, enrolments, recoveries and key use `@integration` (ID-11)
SEB edition reads: The log holds Entra ID sign-ins, refused sign-ins, step-ups, ended sessions and the registering and revoking of machine principals. There are no enrolments, recoveries or keys.
```gherkin
Given the flows of ID-S3, ID-S5, ID-S8, ID-S12 and ID-S20 have run
When an admin with security.manage reads the security log
Then each of those events is present with method, actor, outcome, IP and time
And the log table refuses update and delete
```

### ID-S23 — SSO and SCIM never introduce a password `@integration` (ID-12)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a tenant that switched on an OIDC provider with a verified domain
When a member enrols through it
Then the identity provider replaces the emailed code and no password is stored anywhere
And SCIM provisioning creates members in "invited" state without a credential
And step-up still asks for a fresh passkey assertion
```

### ID-S24 — A tenant IP allow-list blocks other addresses `@integration` (ID-13)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a tenant whose allow-list holds one range
When a member signs in from outside it
Then the request answers 403 with code "ip_not_allowed" and the security log records it
```

### ID-S25 — J-1: invitation to passkey sign-in `@e2e` (ID-01, ID-02, ID-03, AC-ID1, J-1)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given the seeded user awaiting enrolment and the E2E flag making the code deterministic
When they open the invitation link, enter only the code, enrol a passkey through the virtual authenticator, sign out and sign in with the passkey
Then every step succeeds through the real UI
When they request a code for their address from the sign-in page's "First time here?" path
Then the page shows the same neutral message and the mailer sent nothing
```

### ID-S26 — A denied request answers a structured 403 the UI renders as is `@integration` `@e2e` (ID-09)
```gherkin
Given a reader without cases.triage
When they call the triage endpoint
Then the response is 403 with detail, code "permission_denied" and requiredPermission "cases.triage"
And the Restricted screen shows the server's detail and the missing grant in plain words
```

### ID-S27 — SSO proves who a person is and never opens a session on its own `@integration` (ID-12)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a tenant with enforcement on and a member whose account is linked
When the member signs in
Then the passkey is verified first and the response says the identity provider is next
And the challenge is single-use and bound to the user, the tenant, the assertion and this browser
When a response arrives that no challenge asked for, or in a URL rather than a POST
Then it is refused and the security log records "idp_failed"
And there is no route that starts a sign-in at the identity provider
And on a verified domain the provider replaces the emailed code at enrolment and re-enrolment
```

### ID-S28 — A SCIM key carries one scope and its default role holds no admin permission `@integration` (ID-12)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given an admin with security.manage, members.manage and a fresh step-up assertion
When they create a SCIM key on the SSO route
Then the key carries the single scope "scim" and is shown once
When the same scope is asked for on the general API key route
Then the request answers 422
When the SCIM default role is set to, or later edited to hold, members.manage, roles.manage, security.manage or integrations.manage
Then the request is refused, and a SCIM create with such a role is refused too
```

### ID-S29 — A stricter passkey policy binds new passkeys now and old ones from its notice date `@integration` (ID-07)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a tenant whose policy becomes device-bound with a notice date 14 days ahead
When a member registers a synced passkey today
Then the registration answers 422 with code "credential_policy"
When a member signs in with an existing synced passkey before the notice date
Then the sign-in succeeds
When the same member signs in after the notice date
Then the response is 403 with code "credential_policy" and the security log records it
When an admin sets a date or an allow-list that would refuse their own passkeys
Then the request answers 409

### ID-S30 — Platform staff may be a bank's member too `@integration` (ID-01, ID-02, ID-03, D-122)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given an address that holds a platform role
When a tenant admin invites it into the bank
Then the invitation is written and emailed as for anyone else
Given a bank invitation whose address is granted a platform role afterwards
When the invited person enters the emailed code and registers their first passkey
Then the passkey and the membership are written and the full session is in the bank
And that session holds the membership's permissions and no platform permission
```

### ID-S31 — The review scope reaches the queue and never a library row `@integration` (ID-10, AC-PRO1, AC-ID3)
SEB edition reads: A machine principal bound to a library team agent and holding `proposals:review` reads the queue and approves or rejects a proposal it did not file, and a principal without the scope gets 403 naming it. A principal can never step up, and an agent access principal can never hold the scope.
```gherkin
Given a platform key bound to an agent definition and holding "proposals:review"
When it reads the proposal queue and approves, corrects or rejects a proposal it did not file
Then each call succeeds and the change reaches the library only through apply
And a library list value it approves reaches the library the same way, stamped as confirmed by that agent
When it writes to an instrument, provision, obligation or library vocabulary route
Then every such route answers 403 or does not exist, as ID-S21 already proves for every scope
When a key without "proposals:review" calls the same review routes
Then the request answers 403 naming the missing scope
When a key tries a step-up
Then there is no path for it: a key holds no assertion, and the review routes ask for none
And a tenant key carrying "proposals:review" is refused: the scope is platform-only
```

### ID-S32 — A member marks the library as seen and only their own bookmark moves `@integration` (PRO-03, AUD-01, AC-AUD1)
SEB edition reads: There is one kind of session. A person who holds only library team roles has no membership, so their visit answers 404 and writes nothing.
```gherkin
Given a member of a bank whose library bookmark stands at an earlier date
When the tenant app records their visit
Then the answer is 204, their bookmark stands at now and no colleague's bookmark moved
And one audit event in that bank records the visit with the bookmark before and after
When a platform session records a visit
Then the answer is 404 and nothing is written
```

### ID-S33 — Platform staff re-enrol through the owner's shell `@integration` (ID-05)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a platform admin whose passkeys no longer work, with a live session
When the owner runs bootstrap_platform with --reenrol for their address
Then every session is revoked, every passkey retired and the account awaits enrolment
And a platform re-enrolment invitation is emailed, and their platform roles stay
And the security log and an audit event without a tenant record how many were revoked and retired
Given an address that holds no platform role, a bank member's included
When the owner runs the same command for it
Then it is refused and nothing is written
```

### ID-S34 — A person who works in a bank and the console switches between them with a passkey `@integration` `@e2e` (ID-04, ID-06, ID-11, D-122)
Not in the SEB edition: SPEC 7.
```gherkin
Given an account that is a member of a bank and holds a platform role
When it signs in with its passkey
Then the session is in its bank, and GET /me lists the bank as current and the console beside it
When it asks to switch to the console without a fresh step-up
Then the answer is 403 "step_up_required" and the bank session stays live
When it steps up and switches to the console
Then a full session in no bank answers with its access token and a new refresh cookie
And the bank session is revoked with the reason "context_switched" and its token stops working
And the security log records a passkey sign-in to the console with the reason "context_switched"
And the audit trail records session.revoked in the bank and session.context_switched, with the step-up, in the console
When it switches back without a new step-up
Then the answer is 403 "step_up_required": the step-up stayed with the session it was made on
When it steps up on the console session and switches back
Then a new bank session answers and the console session is revoked
Given the account is also an active member of a second bank, as a reader there
When it steps up and switches from the first bank to the second
Then the new session is the second bank's and holds the reader's grants alone
And the first bank's session is revoked, with session.revoked in the first bank and session.context_switched in the second, neither naming the other bank
```

### ID-S35 — Each session of an account in both zones holds its own zone's grants only `@integration` (ID-09, D-122)
Not in the SEB edition: SPEC 7.
```gherkin
Given an account that is a bank's admin and a platform admin
When it calls a console route from its bank session
Then the answer is 403 and GET /me there names no platform role and no platform permission
When it calls a bank route from its console session
Then the answer is 404, or 403 where the route asks for a bank permission first, and GET /me there names no bank, no bank role and no bank permission
```

### ID-S36 — A switch reaches only a place the person holds `@integration` (ID-06, D-122)
Not in the SEB edition: SPEC 7.
```gherkin
Given a bank member without a platform role, with a fresh step-up
When they ask to switch to the console, to a bank they do not belong to, to a bank whose membership was deactivated, or to the bank they are in
Then each answers 404 "not_found", the session stays live and no session is written
And GET /me lists the one bank they hold, so no switch is offered
```

### ID-S37 — The bank sees a member who is platform staff `@integration` `@e2e` (ID-09, ID-11, AUD-01, D-122)
Not in the SEB edition: SPEC 4.1.
```gherkin
Given a member of the bank who holds a passkey
When the owner grants them a platform role with bootstrap_platform
Then the role is granted without a new invitation, and the bank's audit log holds platform_role.assigned for them as well as the platform's
And Admin › Members marks them as platform staff, and nobody else
When the owner re-enrols them with --reenrol
Then their sessions in the bank are revoked too and the bank's audit log records the re-enrolment
```

### ID-S38 — Four eyes holds across the two zones of one account `@integration` (ID-06, TEN-06, PRO-02, D-122)
SEB edition reads: The support access half goes. A person who holds both an organisation role and a library team role files a library proposal and cannot approve it: the approval answers 409 `four_eyes_violation`.
```gherkin
Given an account that is a bank's admin and compliance officer, and a platform admin and library editor
When it asks for support access to its own bank from the console and approves the request from its bank session
Then the approval answers 409 "four_eyes_violation" and the request stays pending
When it files a library proposal from its bank session and approves it from the console
Then the approval answers 409 "four_eyes_violation" and the proposal stays open
```

### ID-S39 — A person who already holds a passkey joins a bank that invited them `@integration` `@e2e` (ID-01, ID-03, ID-06, AC-ID1, D-122)
Not in the SEB edition: SPEC 4.3.
```gherkin
Given a platform admin who holds a passkey and no bank, invited into a bank as a reader
When the invitation link is opened, or a code is asked for the address
Then the answer is the usual one and nothing is sent: the code stays shut to an enrolled account
And the invitation page looks the same to anyone not signed in, offering a code or a passkey sign-in
When they sign in with the passkey and accept the invitation without a fresh step-up
Then the answer is 403 "step_up_required"
When someone signed in as another address sends the same token, or anyone sends a token that names nothing
Then each answers 410 "invitation_expired" and nothing is written
When they step up and accept
Then they are a member with the invitation's roles, the bank's security log records "enrolled" with the reason "invitation_accepted", and its audit trail invitation.accepted with the step-up
And the same step-up moves their session into the bank, which holds the reader's grants alone
When they send an accepted, expired or revoked invitation, or a re-enrolment
Then each answers 410 "invitation_expired"
```

### ID-S40 — A person lets a new device in with the code it shows and their passkey `@integration` `@e2e` (ID-04, ID-06, D-135)
Not in the SEB edition: SPEC 7.
```gherkin
Given a bank admin who holds a passkey on one device only, and a second device that holds none
When the second device asks to be let in
Then it shows an eight-character code, keeps a secret only it holds, and nothing names any account yet
And asking whether it is approved answers no, and claiming a session answers 409 "device_link_pending"
When the admin sends the code with a passkey confirmation made before the code existed
Then the answer is 403 "step_up_required"
When they confirm with their passkey again and send the code, in any case and with or without its dash
Then the answer names the second device's browser, the audit trail records device_link.approved with the step-up, and the admin is emailed that a device was let in
And the same code sent again answers 410 "device_link_expired", and the same confirmation cannot approve another code
When the second device claims from a page the API does not serve
Then the answer is 403 "origin_refused"
When it claims from the app
Then it gets a session that can only register a passkey, logged as "signin" with the method "device_link", and removing a passkey answers 403 "enrolment_only"
When it registers its own passkey
Then it holds a full session for the admin in the same bank, and the claimed session ends
And the secret works once, the admin's first passkey and their own session are unchanged
When the approving session signs out before the claim, or the person is deactivated
Then the claim answers 410 "device_link_expired"
When a code or a secret is past its window, or names nothing
Then each answers 410 "device_link_expired"
```

### ID-S41 — With the single-role setting on, a bank has one role to give `@integration` (ID-09, D-136)
Not in the SEB edition: SPEC 5.
```gherkin
Given a bank with an admin and a member holding the reader role, and the single-role setting on
When the system roles are seeded
Then the bank lists one role, the admin role, and its holder has every bank permission and no platform permission
When the admin gives the member the reader role
Then the answer is 422 "unknown_key", and the member keeps the reader's grants
When the admin gives the member the admin role
Then the member has every bank permission
When the setting is off and the system roles are seeded again
Then the bank lists the seven system roles, and the admin role holds the PRD's admin permissions
```

### ID-S42 — The first sign-in creates the member and sets their roles from Entra ID, with an audit row `@integration` `@e2e` (ID-01, ID-02, ID-03, ID-09, ID-11, ID-12)
```gherkin
Given a person SEB gave the Entra ID app role "ComplianceWatch.compliance_officer", who has never signed in
When they finish the Entra ID sign-in with a token of SEB's tenant
Then an account exists with their Entra object id, name and email, and a membership
And the membership holds the system role "compliance_officer" and no other system role
And one audit row "membership.roles_synced" names the actor "Entra ID" and the roles before and after
And the security log holds a successful "sign_in" by the method "entra"
And they hold a session and land on the path in the app they asked for
When SEB changes their app roles in Entra ID and they sign in again
Then their system roles are exactly the app roles of the new token, with one more audit row
And a custom role an admin gave them in the app is still theirs
When a person whose token holds "ComplianceWatch.library_editor" signs in
Then they hold that library role, with an audit row "platform_role.assignments_synced"
```

### ID-S43 — A person with no role is sent back with no_access and holds no session `@integration` `@e2e` (ID-01, ID-09, ID-11)
```gherkin
Given a person in SEB's Entra ID tenant whose token holds no app role of the app
When they finish the Entra ID sign-in
Then the browser is sent to "/sign-in?error=no_access"
And no account is created and no session is opened
And the security log holds a failed "sign_in" with the reason "no_access"
And a gated screen still sends them to sign in
```

### ID-S44 — A token from another Entra tenant is refused `@integration` (ID-02, ID-03, ID-12)
```gherkin
Given ENTRA_TENANT_ID names SEB's tenant
When a sign-in returns a token whose "tid" names another tenant, with an app role of the app in it
Then the browser is sent to "/sign-in?error=no_access"
And no account, membership, role or session is created
```

### ID-S45 — A removed or deactivated person cannot sign in `@integration` `@e2e` (ID-09, ID-11, ID-12)
```gherkin
Given a person an admin deactivated in the app, who still holds an app role in Entra ID
When they finish the Entra ID sign-in
Then the browser is sent to "/sign-in?error=no_access" and no session is opened
And the security log holds a failed "sign_in" with the reason "no_access" under their account
And their roles are as they were
Given a person an admin removed from the organisation, who still holds an app role in Entra ID
When they finish the Entra ID sign-in
Then they are refused the same way, and their membership stays ended
Given a signed-in person
When an admin deactivates them
Then their next request answers 401
```

### ID-S46 — A step-up opens the window only for a fresh sign-in under the authentication context by the same person `@integration` `@e2e` (ID-06, ID-11, AC-ID3)
```gherkin
Given a signed-in person and a route that needs a step-up
When they call it with no step-up on their session
Then the answer is 403 "step_up_required" with the stepUpUrl "/api/v1/auth/step-up"
When they open that address
Then Entra ID is asked to authenticate them again (prompt "login", max_age 0) with a claims request for the context STEP_UP_AUTH_CONTEXT (default "c1")
When Entra ID returns a token of the same person whose "acrs" holds the context and whose "auth_time" is within STEP_UP_FRESHNESS_MINUTES (default 5)
Then one step_up_event row names the person, their session, the context and the authentication time
And the same session carries the step-up, and the security log holds a successful "step_up"
And the route succeeds until STEP_UP_FRESHNESS_MINUTES after the authentication time, and its audit row names the step-up event
When the returned token lacks the context, or its "auth_time" is older than the window, or its object id is another person's
Then no step_up_event row is written and the security log holds a failed "step_up" with the reason "step_up_failed"
And the browser is sent to "/step-up-done?error=step_up_failed", and the route still answers 403 "step_up_required"
```

### ID-S47 — A session ends at the idle limit and at the absolute limit `@integration` (ID-04, ID-08)
```gherkin
Given SESSION_IDLE_MINUTES is 30 and SESSION_ABSOLUTE_HOURS is 10, and the organisation has set no limits of its own
And a signed-in person
When 31 minutes pass with no request
Then the next request answers 401, and the session is revoked with the reason "idle"
Given a session that is used every few minutes
When 10 hours have passed since it was opened
Then the next request answers 401
And the session is no longer in the person's list of sessions
Given the organisation's security policy sets an absolute limit of 8 hours
When 8 hours have passed since a session was opened
Then the next request answers 401, and the session is revoked with the reason "expired"
```

### ID-S48 — A person lists and revokes their own sessions `@integration` (ID-04, ID-11)
```gherkin
Given a person signed in on two browsers
When they list their sessions (GET /api/v1/auth/sessions)
Then both are listed, the last used first, each with when it was opened, when it was last used, when it ends and its browser
And the session they call from is marked as the current one
And no session of another person is listed
When they end the other session (DELETE /api/v1/auth/sessions/{id})
Then the answer is 204, and the next request from that browser answers 401
And the security log holds "session_revoked" and one audit row "session.revoked" names them
When they end it a second time, or another person tries to end it
Then the answer is 404 and no more rows are written
```

### ID-S49 — Sign-out ends the session `@integration` `@e2e` (ID-04)
```gherkin
Given a signed-in person
When they sign out (POST /api/v1/auth/sign-out)
Then the answer is 204, the session cookie is removed and the session is revoked with the reason "signed_out"
And a request that sends the old cookie again answers 401
And a gated screen sends them to sign in
```

### ID-S50 — A machine principal's Google token maps to its scopes and a revoked principal is refused `@integration` (ID-10)
```gherkin
Given a machine principal with the issuer "google", an agent's service account email as subject, and the scopes "agent-runs:write" and "changes:write"
When a Google ID token for that verified email and the audience MACHINE_AUDIENCE calls a route that needs "agent-runs:write"
Then the call is let in as that agent, and the principal's last use is stamped
When the same token calls a route that needs "proposals:review"
Then the answer is 403 "scope_missing" and names the scope
When a token names an email that is not verified, or an email no principal is registered for
Then the answer is 401 "unauthenticated"
When a person revokes the principal
Then the next call with the same token answers 401 "unauthenticated"
```

### ID-S51 — A person's bearer token reads only and never steps up `@integration` (ID-06, ACC-03, AC-ACC3)
```gherkin
Given a compliance officer and an Entra ID delegated token of theirs for the API's audience
When the token reads a route behind a permission they hold
Then the answer is 200, as that person
When it reads a route behind a permission they lack
Then the answer is 403 "permission_denied"
When it writes on a route behind a permission they hold
Then the answer is 403 "read_only_credential" and nothing is stored
When it calls a route that needs a step-up
Then the answer is 403, because every such route is a write and no step-up window ever opens for a token
When the person loses the role
Then the next call answers 403 "permission_denied"
When the person is deactivated
Then the next call answers 401
And a token whose object id matches no account answers 401
```

### ID-S52 — One session reaches the library console for a person who holds a console page, and nobody else is offered it `@e2e` (ID-04, ID-09, ACC-02)
```gherkin
Given an administrator, who holds a permission that a library console page answers to, and a reader, who holds none
When the administrator signs in
Then the main navigation offers "Library console"
When they follow it
Then they are on the first console page their permissions open, with no second sign-in
And the console's navigation offers the way back to Today and no "Library console" link
When the reader signs in
Then their main navigation offers no "Library console" link
```

### ACC-S3 — A service key acts as the entry and a personal token acts as the person `@integration` `@e2e` (ACC-03)
SEB edition reads: The entry's machine principal acts as the entry, and a person's own Entra ID token acts as the person with that person's permissions and only reads. Nothing is minted, shown once or listed, and there is no tokens.create permission.
```gherkin
Given an agent access entry and a member holding tokens.create
When an admin issues a service key for the entry with a step-up
Then the audit rows of its reads name the entry, not the key id
When the member mints a personal access token with a fresh passkey assertion
Then the token is shown once, carries an expiry, and the audit rows of its reads name the member
And the token's effective permissions are the member's permissions intersected with its scopes
When a member without tokens.create tries to mint one
Then the request answers 403
When either credential is used
Then the security log records it with its own method, beside sign-ins and key use
When the member lists their tokens
Then they see their own token and nobody else's, and never its secret
When an admin with integrations.manage lists the bank's keys
Then the service key and the token appear with their kind, and the entry or the person behind each
When the admin revokes the token
Then its next request answers 401 and the security log records the revocation as a token's
```

### ACC-S9 — A personal token can never step up and dies with the person `@integration` (ACC-03, AC-ACC3)
SEB edition reads: A person's own Entra ID token never steps up, so a route that needs a step-up answers 403. When the person is deactivated the token's next request answers 401, and Entra ID sets the token's expiry.
```gherkin
Given a personal access token held by a compliance officer
When it calls any route carrying @requires_step_up
Then the request answers 403 "step_up_required" and there is no route by which the token could obtain an assertion
When the officer is deactivated, loses their membership, or loses the permission the token's scope depends on
Then the next request on that token is refused, without waiting for a sweep
When a token is minted with no expiry
Then the request is refused
```

### ID-S53 — A session that ends while a person is writing keeps their text for the same person, and never for another `@e2e` (ID-04, ID-08)
```gherkin
Given a person typing an absence on Out of office
And their session is ended from My sessions on another device of theirs
When they press Set out of office
Then "Your session has ended" opens and the page stays as it is
When they sign in again in the window it opens
Then the prompt closes, the date and the delegate are still there, and the second save marks them away
But when another person signs in in that window
Then the page loads afresh for that person, the who panel names them, and the first person's text is gone
```
Added for the SEB edition (SPEC 4.1): sign-in again happens in a window, so a page never loses what a person typed, and never shows it to someone else.

### ID-S54 — An administrator who manages agents cannot register or revoke the identity of a library team agent `@e2e` (ID-10, ID-09)
```gherkin
Given an administrator holding agents.manage without agent_definitions.manage
And an identity the library team registered for one of its agents
When the administrator registers another identity for that agent after a fresh Entra ID sign-in
Then the request answers 403 naming agent_definitions.manage
And the screen says that the library team registers and revokes its own agents' identities, and names no permission
When the administrator tries to revoke the library team's identity
Then the same refusal is shown
And the identity stays live and never used
```
Added for the SEB edition (SPEC 4.2): an identity of a library team agent needs `agent_definitions.manage` as well as `agents.manage`.
