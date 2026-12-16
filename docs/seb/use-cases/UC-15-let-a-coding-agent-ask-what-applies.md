# UC-15 — Let a coding agent ask what applies

| | |
|---|---|
| Primary actor | Coding agent |
| Supporting actors | Administrator, Security administrator, Entra ID, Gemini |
| Goal | Learn, for a product, which obligations apply and how the bank reads them |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when an administrator registers an agent access entry for one of SEB's coding agents.

1. The administrator registers the entry with its name, its purpose, the owning team, and the departments and products the agent serves, with a fresh Entra ID step-up. [ACC-01]
2. The administrator registers the coding agent's Entra ID application on the entry with read scopes only, with a fresh step-up. [ACC-01, ACC-03]
3. A security administrator asks for tenant reach, and a second security administrator approves it with a fresh step-up. [ACC-08]
4. The administrator turns reach on for the entry. [ACC-08]
5. The coding agent calls the API with an Entra ID application token, and the system finds its principal and its entry. [ACC-03]
6. The coding agent describes what it builds and asks what applies. [ACC-06]
7. The system calculates the entry's scope on each request: the terms of its departments and products inside the regulatory scope, where a dimension in which the entry names nothing does not restrict. [ACC-02]
8. The system returns every obligation in that scope, ranked by the description, with SEB's confirmed applicability and reading, and says how many private records it left out. [ACC-06, ACC-04, OWN-04]
9. The system asks Gemini for a short summary, labels it as AI-drafted guidance, logs the call, and puts it above the list, which the model never makes shorter. [ACC-06, AUD-02]
10. The system states the entry, its departments and products and the date of the answer, and names the terms outside the scope that the description touches, from labels only. [ACC-07]
11. The system logs the call with its principal, entry, tool, filters, record count, scope and time, and never the description or other content. [ACC-08]
12. The coding agent reads the register entry of an obligation in its scope. [ACC-04]
13. The system returns the applicability and its reason per legal entity, the status, the reading, the owner and the next review, and never a gap, a case, a comment, evidence or the audit trail. [ACC-04]

The use case ends when the coding agent knows which obligations apply and how SEB reads them.

## Alternative flows

### A1 — The requester approves their own request (at step 3)

1. The system refuses the approval with "four_eyes_violation", and reach stays off. [ACC-08]
2. A second security administrator approves the request. [ACC-08]

The flow rejoins at step 4.

### A2 — Through the MCP server (at step 6)

1. The coding agent lists the tools, and the system offers only the tools that its scopes reach. [ACC-05]
2. The coding agent calls a tool, and the system runs the REST route behind it with the same gates and returns the body of that route. [ACC-05]

The flow rejoins at step 7.

### A3 — No summary (at step 9)

1. The system returns the full list without a summary and says why: the model failed, AI is off, or the monthly cap is reached. [ACC-06, ACC-09]

The flow rejoins at step 10.

### A4 — The register is not open to the entry (at step 8)

1. The system returns the list without SEB's decisions and says why: the principal holds no `tenant:read`, or tenant reach is off. [ACC-04, ACC-08]

The flow rejoins at step 9.

### A5 — A record outside the scope (at step 12)

1. The system answers 404, the same answer as for a record that does not exist. [ACC-02, ACC-04]

The use case ends.

### A6 — A write (at step 6)

1. The coding agent sends a write, through MCP or directly, and the system refuses it with "read_only_credential". [ACC-05]

The use case ends.

### A7 — Too many calls or too large a page (at step 5)

1. The system refuses a call past the principal's rate limit with 429 and records the first refusal in the security log. [ACC-09]
2. The system refuses a page size above the maximum and names the maximum. [ACC-09]

The use case ends.

### A8 — Reach is switched off (at step 12)

1. A security administrator switches tenant reach off with a fresh step-up. [ACC-08]
2. The system refuses every register read of every entry with "tenant_reach_off". [ACC-08]

The use case ends.

### A9 — The entry is revoked (at step 5)

1. The administrator revokes the entry with a fresh step-up. [ACC-01]
2. The system refuses the next call of the principal with 401 and records the revocation in the security log. [ACC-01, ACC-03]

The use case ends.

### A10 — A person's own token (at step 5)

1. A tool calls with a person's delegated Entra ID token, and the system acts as that person with that person's permissions. [ACC-03]
2. The system refuses every write with "read_only_credential" and every route that needs a step-up with "step_up_required". [ACC-03]
3. The system refuses the next request of the token after the person is deactivated. [ACC-03]

The use case ends.

### A11 — Upcoming changes (at step 6)

1. The coding agent reads the upcoming regulatory dates, and the system returns library facts with dates and keys inside the entry's scope and nothing of SEB's own. [HOM-04, ACC-02]

The use case ends.

### A12 — Record an application that touches an entry (at step 12)

1. The coding agent records that a named application touches the register entry and how. [ACC-10]
2. The system writes a linked internal item of the system kind with the entry named as its actor, once however often the record is sent. [ACC-10, REG-05]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-15.1 Register an entry and read inside its scope | Basic, A5, A9 | ACC-S1 | Verified |
| UC-15.2 The scope narrows and never widens | Basic, A5 | ACC-S2 | Implemented |
| UC-15.3 What applies, with a labelled summary | Basic, A3 | ACC-S5 | Verified |
| UC-15.4 The answer states its scope | Basic | ACC-S6 | Verified |
| UC-15.5 Register decisions in scope and nothing else | Basic, A4, A5 | ACC-S4 | Verified |
| UC-15.6 One MCP router, and read only | Basic, A2, A6 | ACC-S7 | Verified |
| UC-15.7 Limits on every call | Basic, A3, A7 | ACC-S8 | Verified |
| UC-15.8 Reach needs two people and stops with one | Basic, A1, A8 | ACC-S11, ACC-S14 | Verified |
| UC-15.9 The access log holds no content | Basic | ACC-S12 | Verified |
| UC-15.10 A person's own token reads as the person | Basic, A10 | ACC-S3 | Verified |
| UC-15.11 A person's own token never steps up | Basic, A10 | ACC-S9 | Implemented |
| UC-15.12 Upcoming changes as library facts | Basic, A11 | HOM-S5 | Verified |
| UC-15.13 A coding agent reads what applies to it, end to end | Basic, A5, A6, A9 | ACC-S13 | Implemented |
| UC-15.14 Which application touches an entry | Basic, A12 | ACC-S10 | Prepared |
