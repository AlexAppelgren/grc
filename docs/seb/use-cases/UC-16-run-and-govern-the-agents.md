# UC-16 — Run and govern the agents

| | |
|---|---|
| Primary actor | Administrator |
| Supporting actors | Own agent, Schedule, Gemini, Regulator source, Entra ID, Platform administrator, Library editor |
| Goal | Run the agents within their scopes and caps, and see what each run did |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when an administrator opens the agents screen.

1. The system shows the organisation's own agents, which the administrator steers, and the library team's agents read only, with their recent runs. [AGT-03, AGT-04]
2. The administrator adds the organisation's own agent from a published definition and switches it on. [AGT-04]
3. The administrator sets the agent's cadence within the limit, its scope, and the monthly budget cap of the organisation's own agents. [AGT-04]
4. The administrator registers the agent's Google service account as its machine principal with its scopes, with a fresh Entra ID step-up. [ID-10]
5. The Schedule finds the agent due, or the administrator chooses "Run now". [AGT-04, AGT-06]
6. The system checks the AI switch and the cap, and opens the run with the newest published version, the trigger and the budget limit before it starts the agent. [AGT-03, AGT-04, AGT-06]
7. The system stores the run's scope: the agent's own scope, or else the operating markets first and then the watched markets. [AGT-04]
8. The system starts the agent on Agent Runtime with one start message, and the agent reads the lists that its definition names. [AGT-06, AGT-02]
9. The agent asks the source gateway for a page on an allowlisted host under its own run. [AGT-07, AGT-01]
10. The worker's fetcher gets the page from the regulator source through the egress proxy and keeps only the visible text, the links and the hash of the body. [AGT-07]
11. The system screens the text for instructions to a model and gives the agent the text with its flags as untrusted data. [AGT-07]
12. The agent counts a document outside the sector scope as a source check and nothing more, and never fetches or restates the text of a standard. [AGT-08]
13. The agent asks Gemini and logs each model call through the agent API, and the system adds the cost to the run. [AGT-01, AUD-02]
14. The agent reports its findings with existing list keys only, and the system files them as the organisation's own proposals with the flags of each cited page that the gateway flagged. [AGT-02, AGT-07, OWN-02]
15. The agent closes the run with its counts. [AGT-01]
16. The administrator reads the run history with the findings, the out-of-scope count and the cost, and the spend of this month. [AGT-04]

The use case ends when the administrator has seen what the run did and what it cost.

## Alternative flows

### A1 — One of the library team's agents (at step 2)

1. The administrator tries to add, steer, cap or stop one of the library team's agents. [AGT-03]
2. The system refuses with 403 and names `agent_definitions.manage`, and nothing about that agent changes. [AGT-03]

The use case ends.

### A2 — A cadence above the limit (at step 3)

1. The system refuses the cadence with "above_plan_limit". [AGT-04]
2. The administrator chooses a cadence within the limit. [AGT-04]

The flow rejoins at step 3.

### A3 — The cap is reached (at step 6)

1. The system opens no run: "Run now" answers "budget_cap_reached", a scheduled run waits, and the system tells the people who manage agents. [AGT-04]

The use case ends.

### A4 — AI is off (at step 6)

1. The administrator switches all AI features off. [AGT-04]
2. The system starts no run of the organisation's own agents, and the library team's agents keep their schedule. [AGT-04]

The use case ends.

### A5 — Ask the agent for research (at step 5)

1. The administrator asks the organisation's own agent to run now, to check a registered source, to check an address or to research a topic. [AGT-05]
2. The system refuses an address that does not pass the rule of the source gateway, and fetches nothing itself. [AGT-05, AGT-07]
3. The system refuses a re-tag of library records, because only the library team asks for one. [AGT-05]
4. The system keeps the request for the agent's next run. [AGT-05]

The flow rejoins at step 6.

### A6 — A scope item is approved (at step 5)

1. The system opens one research request for the organisation's own agent that names the approved scope item, or records why the request waits. [AGT-05, OWN-02]
2. The system gives the agent only the item's keys and its shortened name, official reference and address, screened as untrusted. [OWN-02]

The flow rejoins at step 6.

### A7 — An address that the gateway refuses (at step 9)

1. The system stores the fetch as "refused" with a reason code when the address is not https, names credentials, a port other than 443 or an IP address, or is on no allowlisted host, and the fetcher never takes it. [AGT-07, AGT-08]

The flow rejoins at step 9.

### A8 — The page cannot be read (at step 10)

1. The fetcher ends the fetch as "failed" with a reason and no page text when the body is too large, the site answers 400 or above, the content type is not read, a browser challenge answers, the site is too slow, a redirect leaves the allowlist, or the fetch stays stuck. [AGT-07, AGT-08]
2. The agent counts the failed check and does not work around it. [AGT-08]

The flow rejoins at step 12.

### A9 — The page was fetched a short time ago (at step 10)

1. The system ends the fetch at once from the earlier fetch, sends nothing out, and counts it against the run's fetch budget. [AGT-07]

The flow rejoins at step 11.

### A10 — The fetch budget is spent (at step 9)

1. The system answers "fetch_budget_exhausted", the agent reads it as data, and the run continues. [AGT-07, AGT-06]

The flow rejoins at step 12.

### A11 — A call outside the agent's own open run (at step 9)

1. The system answers 404 when another principal asks under the run or reads its fetches, 422 "run_not_open" when the run is closed, and 403 to a person or to a principal without `library:read`. [AGT-01, AGT-07]

The use case ends.

### A12 — A model call log is sent again, or the call failed (at step 13)

1. The system answers a repeated log with the same idempotency key with the first row and counts the cost once, and refuses other values under that key with "idempotency_conflict". [AGT-01, AUD-02]
2. The system logs a failed model call with the stop reason "failed" and its estimated cost. [AGT-01, AUD-02]

The flow rejoins at step 14.

### A13 — A finding that the organisation may not file (at step 14)

1. The system refuses a finding against a record of the shared library and writes nothing, because the organisation's agent never writes the shared library. [OWN-02, AGT-04]
2. The system refuses an instrument whose official reference the organisation already holds, with "already_in_our_library". [OWN-02]
3. The system refuses a finding whose risk flags are not a list of short keys, with "invalid_runner_event". [AGT-07]

The flow rejoins at step 15.

### A14 — Stop a run (at step 13)

1. The administrator chooses "Stop run". [AGT-04]
2. The system interrupts the run, and its status says so. [AGT-04]

The flow rejoins at step 16.

### A15 — The library team's agents run (at step 5)

1. The Schedule starts the schedule of the library team's agents. [AGT-06]
2. The system opens a run for each due agent of the library team with its pinned version and console settings, reads no setting of the organisation, and sweeps every covered jurisdiction. [AGT-03, AGT-06]
3. The agent's principal works only under its own run through the agent API: it logs source checks, registers changes, files proposals into the shared queue and closes the run. [AGT-01, AGT-02]
4. The system refuses the principal of an agent of the organisation on every watch write with "tenant_agents_not_available". [AGT-01]
5. The platform administrator reads the run in the console's list of runs. [AGT-03]

The use case ends.

### A16 — The platform administrator changes a definition (at step 6)

1. A platform administrator publishes the next version of a definition from the shipped folder with a fresh Entra ID step-up, or sets a library team agent's model, cadence and budget in the console. [AGT-03]
2. The system pins the new version on the runs that it opens after that, and earlier runs keep their version. [AGT-03]

The flow rejoins at step 6.

### A17 — A re-tag of library records (at step 5)

1. A library editor asks one of the library team's agents in the console to re-tag library records. [AGT-05]
2. The system opens the agent's run with the trigger "request". [AGT-05]
3. The run files one batch proposal with a preview and never edits the library. [AGT-05]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-16.1 Steer the organisation's own agent | Basic, A2, A14 | AGT-S5 | Verified |
| UC-16.2 The app opens each run before the agent starts | Basic | AGT-S8 | Verified |
| UC-16.3 A run's scope follows the markets | Basic, A15 | AGT-S11 | Implemented |
| UC-16.4 The agent reads the lists at the start of a run | Basic | AGT-S3 | Implemented |
| UC-16.5 Read a page through the source gateway | Basic | AGT-S20, AGT-S24, AGT-S27 | Verified |
| UC-16.6 Documents outside the sector are counted | Basic | AGT-S12 | Implemented |
| UC-16.7 The gateway's flags reach the proposals | Basic, A13 | AGT-S19 | Verified |
| UC-16.8 The library team's agents stay theirs | Basic, A1, A4 | AGT-S13 | Verified |
| UC-16.9 The cap and the AI switch | Basic, A3, A4 | AGT-S6 | Verified |
| UC-16.10 Ask the agent for research | Basic, A5 | AGT-S7 | Implemented |
| UC-16.11 Research for an approved scope item | Basic, A6, A13 | AGT-S14, AGT-S16 | Verified |
| UC-16.12 Addresses that the gateway refuses | Basic, A7 | AGT-S21 | Verified |
| UC-16.13 Pages that cannot be read | Basic, A8 | AGT-S22, AGT-S23, AGT-S27 | Verified |
| UC-16.14 The cache and the fetch budget | Basic, A9, A10 | AGT-S25 | Verified |
| UC-16.15 Only the run's own principal asks under it | Basic, A11 | AGT-S26 | Verified |
| UC-16.16 Each model call is logged once | Basic, A12 | AGT-S17, AGT-S18 | Verified |
| UC-16.17 The library team's agents run on their schedule | Basic, A15 | AGT-S1 | Verified |
| UC-16.18 A new version of a definition | Basic, A16 | AGT-S4 | Verified |
| UC-16.19 A re-tag files one batch | Basic, A17 | AGT-S7 | Prepared |

UC-16.10 stays Implemented although its test case passes: the AGT-S7 test checks that the run opens, not what it files. UC-16.19 stays Prepared: the filing of a re-tag's batch is not built (SPEC section 15).
