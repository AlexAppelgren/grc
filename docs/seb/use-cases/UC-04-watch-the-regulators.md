# UC-04 — Watch the regulators

| | |
|---|---|
| Primary actor | Research agent |
| Supporting actors | Schedule, Regulator source, Gemini |
| Goal | Find each new regulatory change at its source and register it with its facts |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when the worker's schedule finds the `watch-sweeper` due and opens its run.

1. The system opens the run with the published definition version, the trigger, the scope and the budget limits, and starts the agent on Agent Runtime with one start message. [AGT-06, AGT-03]
2. The research agent reads the change types, the flags, the terms, the authorities and the registered sources that it may use. [AGT-02, WAT-01, WAT-03]
3. The research agent asks the source gateway for the page of a source, under its own open run. [AGT-07, AGT-01]
4. The system checks the address against the allowlist, counts the request against the fetch budget of the run, and queues the fetch. [AGT-07, AGT-08]
5. The worker's fetcher gets the page through the egress proxy, keeps the visible text, screens it for instructions aimed at a model, and stores the result with its flags. [AGT-07]
6. The research agent reads the page as untrusted text and logs the source check with its result. [AGT-07, WAT-01, AGT-01]
7. The research agent classifies what it found with Gemini and logs each model call through the API. [AGT-01, AUD-02]
8. The research agent asks for similar records to find the change and the obligations that it affects. [AGT-01]
9. The research agent registers the change with its stable key, type, regime, flags, timeline, pages, links to the affected obligations with a confidence, and a drafted "So what?". [WAT-02, WAT-03, WAT-04, WAT-05, AGT-01]
10. The system stores one change per stable key, keeps each classification as a suggestion that names the agent, labels the "So what?" as AI-drafted, and adds the flags of the gateway to each page that the change cites. [WAT-02, WAT-03, WAT-05, AGT-07]
11. The research agent files a proposal for each library record that the page changes, with a source for each changed field. [PRO-01, AGT-01]
12. The research agent re-checks the library records of the sources that it checked, and files a proposal for each record that no longer agrees with its source. [WAT-01, AUD-03]
13. The research agent closes the run with its counts, and the system shows the findings of the run and the coverage log of each source. [AGT-01, WAT-01]

The use case ends when the run is closed, each new change waits for triage, and each proposal waits for review.

## Alternative flows

### A1 — Address refused (at step 4)

1. The system stores the fetch as refused with a reason code when the address is not https, names a user or a password, names a port other than 443, is a literal IP address, or is on a host that the allowlist does not hold. [AGT-07, AGT-08]
2. The research agent reads the refusal as data and goes to the next source. [AGT-07]

The flow rejoins at step 3.

### A2 — Fetch budget spent (at step 4)

1. The system answers `fetch_budget_exhausted` for a request over the fetch budget of the pinned version, and the run continues. [AGT-07, AGT-06]
2. The research agent works with the pages that it has read. [AGT-07]

The flow rejoins at step 9.

### A3 — Page from the cache (at step 5)

1. The system answers at once with a page fetched less than `FETCH_CACHE_MINUTES` ago, names the earlier fetch, and counts the request against the budget. [AGT-07]

The flow rejoins at step 6.

### A4 — Page cannot be read (at step 5)

1. The fetch ends once as failed, with a reason code and no page text, when a redirect leaves the allowlist, the body is too large, the site answers with an error or a browser challenge, the type cannot be read, or the time runs out. [AGT-07]
2. The research agent logs a failed check, and the coverage log shows the source as stale. [WAT-01]

The flow rejoins at step 3.

### A5 — Page that addresses a model (at step 5)

1. The screen flags a page whose hidden text or comment carries an instruction aimed at a model, and keeps the hidden text from the agent. [AGT-07]
2. The system adds the flag to each change, page and proposal that cites the page, whatever the agent reports. [AGT-07, WAT-02, PRO-01]
3. The system refuses an agent's approval or confirmation of what carries the flag with `risk_flagged`, so a person decides it. [AGT-07, PRO-02]

The flow rejoins at step 6.

### A6 — A known reform (at step 10)

1. The system answers a known stable key with the existing change, links the new page to it as a duplicate, and creates no second change. [WAT-02]

The flow rejoins at step 11.

### A7 — Key or regime refused (at step 10)

1. The system refuses a key that no list holds with `unknown_key` and the valid keys, a change without a regime with `regime_required`, and a standard term on a change from a national supervisor, and stores nothing. [WAT-03, AGT-02]
2. The research agent uses the valid keys and registers the change again. [AGT-02]

The flow rejoins at step 9.

### A8 — Outside the sector scope (at step 6)

1. The research agent counts a document outside the sector scope as a source check and nothing else: it registers no change and files no proposal. [AGT-08]

The flow rejoins at step 3.

### A9 — A new edition of a standard (at step 9)

1. The research agent registers one change for each edition or amendment of a standard from its public metadata, with a timeline from draft to publication and a key date for the end of the transition. [WAT-07]
2. The system keeps no snapshot of a page of a standards publisher, and makes no automated check of a source of the standards body kind. [WAT-07, AGT-08]

The flow rejoins at step 10.

### A10 — Not the run's principal (at step 3)

1. The system answers 404 to another principal that asks under the run or reads one of its fetches, 422 `run_not_open` for a closed run, and 403 to a person or to a principal without the scope `library:read`. [AGT-01, AGT-07]

The use case ends.

### A11 — Model-call log sent again (at step 7)

1. The research agent sends a lost model-call log again with the same idempotency key. [AGT-01]
2. The system answers with the first log row, and the cost of the run counts the call once. [AGT-01, AUD-02]

The flow rejoins at step 8.

### A12 — A model call fails (at step 7)

1. The research agent logs the failed call with the stop reason "failed", no output and its estimated cost. [AGT-01, AUD-02]
2. The system adds the cost to the run and to the monthly budget. [AGT-01, AUD-02]

The flow rejoins at step 7.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-04.1 A sweep registers a change and files a proposal | Basic | AGT-S1, AGT-S8, AGT-S20, WAT-S1, WAT-S2, WAT-S4, WAT-S6, WAT-S7, PRO-S1, PRO-S6 | Verified |
| UC-04.2 From a regulator's page to a version a member reads | Basic | AGT-S10 | Implemented |
| UC-04.3 The re-check proposes the correction | Basic | WAT-S12 | Implemented |
| UC-04.4 The gateway refuses or cannot read a page | Basic, A1, A2, A3, A4 | AGT-S21, AGT-S22, AGT-S23, AGT-S25, AGT-S27, AGT-S28, WAT-S1 | Verified |
| UC-04.5 A page that addresses a model | Basic, A5 | AGT-S9, AGT-S24, WAT-S13, PRO-S22, PRO-S23 | Verified |
| UC-04.6 One record per reform | Basic, A6 | AGT-S2, WAT-S3 | Verified |
| UC-04.7 Keys and regimes from the lists | Basic, A7 | WAT-S5, WAT-S11 | Verified |
| UC-04.8 Agents use existing keys only | Basic, A7 | AGT-S3 | Implemented |
| UC-04.9 Outside the sector scope | Basic, A8 | AGT-S12 | Prepared |
| UC-04.10 A new edition of a standard | Basic, A9 | WAT-S10, WAT-S11 | Verified |
| UC-04.11 Only the run's own principal | Basic, A10 | AGT-S26 | Verified |
| UC-04.12 Every model call is logged once | Basic, A11, A12 | AGT-S17, AGT-S18 | Verified |
