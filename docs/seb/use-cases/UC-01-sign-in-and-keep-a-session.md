# UC-01 — Sign in and keep a session

| | |
|---|---|
| Primary actor | Member |
| Supporting actors | Entra ID, Administrator |
| Goal | Reach the work their roles allow, and only that, without a password |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a member opens a screen of the app and holds no session.

1. The system sends the member to the sign-in screen. [ID-02]
2. The member chooses to sign in with their SEB account. [ID-02, ID-03]
3. The system sends the member to Entra ID with the code flow and PKCE, and keeps the local path that the member asked for. [ID-02, ID-12]
4. The member signs in at Entra ID under SEB's own policies, and gives no password, passkey or code to the app. [ID-03, ID-12]
5. The system checks that the token comes from SEB's Entra ID tenant, and finds the member by their object id or creates them at their first sign-in. [ID-01, ID-12]
6. The system sets the member's system roles to the app roles in the token, keeps the custom roles that an administrator gave in the app, and writes an audit row for each change with the actor "Entra ID". [ID-01, ID-09, AUD-01]
7. The system writes a successful sign-in to the security log, opens a session on the server, and sends the member to the path they asked for. [ID-04, ID-11]
8. The system loads the member's permissions again at each request, and shows only the screens and actions that those permissions allow. [ID-09]
9. The system shows the screens in the language that the member reads in, with dates and times in the organisation's timezone. [I18N-02, TEN-01]
10. The member starts a sensitive action. [ID-06]
11. The system answers that the action needs a step-up, and opens Entra ID in a window with a request for a fresh sign-in under the authentication context. [ID-06]
12. The member signs in again at Entra ID. [ID-06]
13. The system checks that the token is the same person's, holds the context and is fresh, writes a step-up event and the security log, and the screen tries the action again. [ID-06, ID-11]
14. The system completes the action, and its audit row names the step-up event. [ID-06, AUD-01]
15. The member lists their own sessions and ends a session on another device. [ID-04]
16. The system writes the ended session to the security log and the audit trail, and answers the next request from that device with 401. [ID-04, ID-11]
17. The member signs out. [ID-04]
18. The system ends the session and removes the session cookie. [ID-04]

The use case ends when the member has signed out and no session of theirs is open.

## Alternative flows

### A1 — No app role in the token (at step 6)

1. The system finds no app role of the app in the token, removes the roles that Entra ID gave, and ends every open session of the member. [ID-01, ID-09, ID-12]
2. The system writes a refused sign-in with the reason "no_access" to the security log, opens no session, and sends the browser back to the sign-in screen. [ID-11]

The use case ends.

### A2 — A token from another Entra ID tenant (at step 5)

1. The system refuses a token whose tenant is not SEB's, and creates no account, membership, role or session. [ID-02, ID-12]

The use case ends.

### A3 — A removed or deactivated member signs in (at step 5)

1. The system finds that an administrator removed or deactivated the member, and keeps their roles as they were. [ID-09, ID-12]
2. The system writes a refused sign-in under their account to the security log, opens no session, and sends the browser back to the sign-in screen. [ID-11]

The use case ends.

### A4 — Deactivated during a session (at step 8)

1. An administrator deactivates the member. [ID-09]
2. The system answers the member's next request with 401. [ID-12]

The use case ends.

### A5 — An action the member's permissions do not allow (at step 8)

1. The system refuses the request with 403, the code "permission_denied" and the permission that is missing. [ID-09]
2. The screen shows the server's reason and the missing permission in plain words. [ID-09]

The flow rejoins at step 8.

### A6 — The step-up fails (at step 13)

1. The system finds a token without the context, an authentication time older than the window, or another person's object id. [ID-06]
2. The system writes no step-up event, writes a failed step-up to the security log, and the action still answers that it needs a step-up. [ID-06, ID-11]

The flow rejoins at step 10.

### A7 — No app role at the step-up (at step 13)

1. The system finds no app role of the app in the step-up token, removes the roles that Entra ID gave, and ends every session of the member, as a sign-in does. [ID-06, ID-12]

The use case ends.

### A8 — The session reaches its limit (at step 8)

1. The system ends a session that had no request for the idle limit, or that is older than the absolute limit, and answers its next request with 401. [ID-04, ID-08]
2. The screen keeps the page as it is and opens a window where the member can sign in again. [ID-04, ID-08]
3. The member signs in again in the window. [ID-04]
4. The system closes the window, and the page keeps what the member typed. [ID-04]
5. When another person signs in in that window, the system loads the page again for that person, and the first member's text is gone. [ID-04, ID-08]

The flow rejoins at step 8.

### A9 — A member who is also on the library team (at step 8)

1. The system gives one session every permission of the member's organisation roles and library team roles, and the main navigation offers the library console. [ID-04, ID-09]
2. The member opens the library console with no second sign-in, and its navigation offers the way back to Today. [ID-09]
3. The system refuses the member's approval of a library proposal that the member filed. [ID-06, PRO-02]

The flow rejoins at step 8.

### A10 — A call from the member's own tool (at step 8)

1. A tool calls the API with the member's own Entra ID token, and the system acts as the member with the member's permissions. [ID-06, ACC-03]
2. The system refuses every write from the token with "read_only_credential", and no step-up window ever opens for it. [ID-06, ACC-03]

The use case ends.

### A11 — The member changes their language (at step 9)

1. The member chooses another language in their account. [I18N-02]
2. The system stores the choice with an audit row, and shows every screen and every list label in that language. [I18N-02, AUD-01]

The flow rejoins at step 9.

### A12 — The member marks the library as seen (at step 8)

1. The member marks the library updates as seen. [PRO-03]
2. The system moves only that member's bookmark and writes an audit row. [PRO-03, AUD-01]

The flow rejoins at step 8.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-01.1 Sign in with Entra ID and land where asked | Basic | ID-S42 | Verified |
| UC-01.2 No password exists in the app | Basic | ID-S7 | Implemented |
| UC-01.3 Sign-ins that are refused | Basic, A1, A2, A3 | ID-S43, ID-S44, ID-S45 | Verified |
| UC-01.4 Deactivated during a session | Basic, A4 | ID-S45 | Verified |
| UC-01.5 Permissions decide what the member reaches | Basic, A5 | ID-S26 | Verified |
| UC-01.6 Step up with a fresh Entra ID sign-in | Basic, A6, A7 | ID-S14, ID-S46 | Verified |
| UC-01.7 The audit row names the step-up | Basic | ID-S15 | Implemented |
| UC-01.8 See and end sessions, and sign out | Basic | ID-S11, ID-S48, ID-S49 | Verified |
| UC-01.9 Sessions end at their limits and keep the member's text | Basic, A8 | ID-S47, ID-S53 | Verified |
| UC-01.10 One session for both kinds of role | Basic, A9 | ID-S52 | Verified |
| UC-01.11 Four eyes across both kinds of role | Basic, A9 | ID-S38 | Implemented |
| UC-01.12 The member's own token reads only | Basic, A10 | ID-S51 | Verified |
| UC-01.13 Read the app in one's own language | Basic, A11 | I18N-S3 | Verified |
| UC-01.14 Dates in the reader's language and the organisation's timezone | Basic, A11 | I18N-S4 | Verified |
| UC-01.15 The member's own library bookmark | Basic, A12 | ID-S32 | Verified |
