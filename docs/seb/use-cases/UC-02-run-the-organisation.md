# UC-02 — Run the organisation

| | |
|---|---|
| Primary actor | Administrator |
| Supporting actors | Entra ID, Security administrator, Member, Public register, Schedule |
| Goal | Keep the members, roles, teams, departments and legal entities true |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when an administrator opens Admin.

1. The system shows only the admin screens whose permissions the administrator holds, because each admin duty is a separate permission. [ADM-01, ADM-03]
2. The administrator sets the organisation's name, timezone and order of content languages. [TEN-01]
3. The system stores the profile with an audit row, and shows the onboarding checklist with the steps that are still to do. [TEN-01, AUD-01]
4. The administrator adds the legal entities, the departments with their heads, and the products, each scoped with terms from the dimensions that obligations use. [TEN-02]
5. The administrator records a licence or a certificate that a legal entity holds, with its validity, its next audit and its owner. [TEN-02]
6. The administrator adds the teams, puts each team in a department, and puts members in the teams. [TEN-02, TEN-03]
7. The administrator creates a custom role from the permissions of the app, with a fresh Entra ID step-up. [ID-09, ID-06]
8. The administrator gives a member the custom role with a step-up, and the system keeps the member's system roles as Entra ID sets them. [ADM-01, ID-09, ID-06]
9. The administrator ends a member's sessions. [ADM-01, ID-04]
10. The system writes each ended session to the security log and the audit trail, and answers the member's next request with 401. [ID-04, ID-11, AUD-01]

The use case ends when the members, roles, teams, departments and legal entities match the organisation.

## Alternative flows

### A1 — Fill in the legal entities from the public registers (at step 4)

1. The administrator looks up an organisation number or an LEI. [TEN-07]
2. The system reads the group from GLEIF and each Swedish company's business, licences and branches from Finansinspektionen, as a job through the worker. [TEN-07]
3. The system lists the companies with the date it read them, and marks each company that is already in the organisation. [TEN-07]
4. The administrator chooses the companies to add. [TEN-07]
5. The system adds each one as a legal entity with its register facts and an audit row, and writes no licence row and no scope term. [TEN-07, AUD-01]

The flow rejoins at step 5.

### A2 — No company carries the number (at step 4)

1. The system ends the lookup job with "lookup_not_found" and adds nothing. [TEN-07]

The flow rejoins at step 4.

### A3 — The nightly re-read of the registers (at step 5)

1. The schedule starts the re-read of the register facts each night. [TEN-08]
2. The system stores each changed fact with the date it read it and an audit row, and changes no organisation row, licence row or scope term. [TEN-08, AUD-01]
3. The system keeps the stored facts as they were when a register cannot be reached. [TEN-08]

The flow rejoins at step 5.

### A4 — A member reads the licences (at step 5)

1. A member with no admin permission opens the licences of the organisation. [TEN-02, TEN-07]
2. The system shows each legal entity with the register's lines, the scope terms that each line brings, the lines it does not use for the scope, and the certificates that SEB recorded. [TEN-07, FP-05]

The flow rejoins at step 5.

### A5 — The system refuses a field (at step 4)

1. The system refuses a stale version, an unknown member, an unknown term or an invalid value, and names the field. [TEN-02]
2. The screen marks the field and explains the refusal in the reader's language, with the server's own line under it. [TEN-02, I18N-02]

The flow rejoins at step 4.

### A6 — The administrator's own roles (at step 8)

1. The system refuses a change of the administrator's own roles, or of the permissions of a role that they hold. [ADM-03, ID-09]
2. The screen tells the administrator to ask another administrator. [ADM-03]

The flow rejoins at step 9.

### A7 — The last administrator (at step 8)

1. The system refuses a change that leaves no active member who can manage members, with the code "last_admin". [ID-09]

The flow rejoins at step 9.

### A8 — Remove a member who owns open work (at step 9)

1. The administrator opens the removal of a member. [TEN-05]
2. The system lists the work that the member owns by kind, the items they take part in and their teams, and changes nothing yet. [TEN-05, COL-04]
3. The administrator names a new owner for each kind and confirms with a step-up. [TEN-05, ID-06]
4. The system moves each item, ends the member's participations and team memberships, deactivates them and ends their sessions, in one transaction with one audit row for each item. [TEN-05, COL-04, AUD-01]
5. The system keeps the work that a team owns with the team. [TEN-03]

The use case ends.

### A9 — The security administrator sets the session limits (at step 9)

1. The security administrator sets the idle limit and the absolute limit of a session, with a step-up. [ID-08, ID-06]
2. The system refuses a limit outside the platform's bounds, and otherwise stores both limits with an audit row. [ID-08, AUD-01]
3. The system applies the new limits to each session at its next request, and tells the other security administrators. [ID-08]

The flow rejoins at step 9.

### A10 — A member is away (at step 6)

1. A member sets an absence with an end date and a delegate. [TEN-04]
2. The system refuses a delegate who cannot approve all that the member approves, and a second open absence. [TEN-04]
3. The system sends the member's sign-off requests and triage reminders to the delegate until the absence ends. [TEN-04, COL-02]

The flow rejoins at step 7.

### A11 — Give an agent or another system its identity (at step 9)

1. The administrator registers a machine identity, a Google service account for an agent or an Entra ID application for an integration, with its scopes and a step-up. [ID-10, ID-06]
2. The system stores the identity, its scopes and its last use and no secret, refuses a scope that its kind may not hold, and writes the security log and an audit row. [ID-10, ID-11, AUD-01]
3. The machine calls with a token from its own platform, and the system lets it do only what its scopes allow. [ID-10]
4. The system refuses every library write from a machine, and lets only a library team agent with the review scope decide a proposal that it did not file. [ID-10, PRO-01]
5. The administrator revokes the identity, and the system answers its next call with 401. [ID-10, ID-11]

The flow rejoins at step 9.

### A12 — The identity of a library team agent (at step 9)

1. An administrator who holds `agents.manage` but not `agent_definitions.manage` registers or revokes the identity of an agent of the library team, with a step-up. [ID-10, ID-06]
2. The system refuses with 403, the screen says in words that the library team registers and revokes its own agents' identities, and the identity stays as it was. [ID-10, ID-09]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-02.1 Set up the organisation's profile | Basic | TEN-S1, TEN-S17 | Verified |
| UC-02.2 Each admin duty is its own permission | Basic | ADM-S1, ADM-S3 | Verified |
| UC-02.3 Legal entities, departments, teams and products | Basic | TEN-S2, TEN-S8, TEN-S10 | Verified |
| UC-02.4 Custom roles for members | Basic | ID-S18 | Verified |
| UC-02.5 The members screen from end to end | Basic | ADM-S2 | Verified |
| UC-02.6 Nobody changes their own roles, and one administrator stays | Basic, A6, A7 | ADM-S22, ID-S19 | Implemented |
| UC-02.7 Legal entities from the public registers | Basic, A1, A2 | TEN-S13 | Verified |
| UC-02.8 The nightly re-read changes only the facts | Basic, A3 | TEN-S14 | Verified |
| UC-02.9 What each licence brings into scope | Basic, A4 | TEN-S15, TEN-S16 | Verified |
| UC-02.10 A stale or unknown value is refused | Basic, A5 | TEN-S8 | Verified |
| UC-02.11 A refusal in the reader's language | Basic, A5 | TEN-S18 | Verified |
| UC-02.12 Remove a member and end what they took part in | Basic, A8 | TEN-S9 | Verified |
| UC-02.13 Remove a member and hand their work over | Basic, A8 | TEN-S3, TEN-S5 | Implemented |
| UC-02.14 The organisation's session limits | Basic, A9 | ID-S17 | Verified |
| UC-02.15 A delegate while a member is away | Basic, A10 | TEN-S4 | Verified |
| UC-02.16 A machine identity with scopes and no secret | Basic, A11 | ID-S20, ID-S50 | Verified |
| UC-02.17 No machine scope reaches a library row | Basic, A11 | ID-S21, ID-S31 | Implemented |
| UC-02.18 A library team agent's identity stays the library team's | Basic, A12 | ID-S54 | Verified |
