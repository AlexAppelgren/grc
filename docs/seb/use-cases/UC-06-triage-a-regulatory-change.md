# UC-06 — Triage a regulatory change

| | |
|---|---|
| Primary actor | Compliance officer |
| Supporting actors | Owner, Confirming agent, Library editor |
| Goal | Decide what a new change means for the bank and who owns the response |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a compliance officer opens Watch on the tab "Needs triage".

1. The system lists each change whose one case is in "Needs triage", with its type, urgency and flags as pills, its authority and its date. [CAS-01, WAT-03]
2. The officer filters the feed by "In our scope", regime, change type, urgency or week, and opens a change. [CAS-01, WAT-03]
3. The system shows the timeline of the change from consultation to entry into force, each date at the precision the source stated, in the officer's language. [WAT-02]
4. The system shows the type, the flags and the scope as suggestions that name the agent, until another principal confirms them. [WAT-03]
5. The system shows the obligations that the change affects, each with the agent's confidence, as suggestions. [WAT-04]
6. The system shows the "So what?" that the agent drafted, with the label for an AI draft. [WAT-05]
7. The officer chooses "Confirm wording", or rewrites the text and chooses "Save and confirm". [WAT-05]
8. The system marks the organisation's copy as confirmed with the person and the time, and removes the AI label. [WAT-05]
9. The officer chooses "Confirm link" on each correct obligation and "Not related" on each wrong one. [WAT-04]
10. The system stores each decision on the organisation's case with an audit event, hides a removed link from the change page, and changes no library row. [WAT-04, AUD-01]
11. The officer chooses "Confirm and assign" with an urgency and an owner. [CAS-02]
12. The system moves the case to assigned, shows the urgency as a pill in the tone of its order, and lists the moves that the case now allows. [CAS-02, CAS-08]
13. The system tells the owner that the case is theirs. [CAS-02, COL-02]

The use case ends when the case has an urgency and an owner, and the owner knows it.

## Alternative flows

### A1 — Start from Today (at step 1)

1. The officer opens Today and opens the lead change. [HOM-01]

The flow rejoins at step 3.

### A2 — See where the feed stands (at step 1)

1. The officer opens the tab "Coverage". [WAT-01]
2. The system shows each source with its cadence, the time of its last check and the result, and marks a source as stale after a failed check, with the error. [WAT-01]

The flow rejoins at step 2.

### A3 — Ask for a source that the agents do not read (at step 1)

1. The officer asks for a source by the address of a public page in a market that the organisation watches. [WAT-06]
2. The system checks that the address uses https, holds no credentials, is on a public host, is not a standards publisher and is not a source that exists. [WAT-06]
3. The system registers the source as the organisation's own, within the cap, and writes one audit event. [WAT-06]
4. The system checks the host again at the start of each run. [WAT-06]

The use case ends.

### A4 — A new edition of a standard (at step 1)

1. The system lists a change to a standard only when the organisation follows that standard. [WAT-07]
2. The system keeps one change for each edition or amendment, and adds the draft and the publication to its timeline when the agent registers the same change again. [WAT-02, WAT-07]
3. The system shows the end of the transition as the key date, in the feed and on the roadmap. [WAT-07, HOM-03]

The flow rejoins at step 2.

### A5 — Library facts are not the officer's to confirm (at step 4)

1. The system gives the officer no control to confirm the type, the flags or the scope, because they are facts of the shared library. [WAT-03]
2. An agent of another definition confirms them, and the system shows them as machine-confirmed, with the names of both agents, never as checked by a person. [WAT-03]
3. A library editor can confirm one after a fresh Entra ID sign-in under the step-up authentication context, and the system then shows it as confirmed by a person. [WAT-03]

The flow rejoins at step 5.

### A6 — No owner (at step 11)

1. The system refuses the triage without an owner, names the owner field and stores nothing. [CAS-02]
2. The officer chooses an owner. [CAS-02]

The flow rejoins at step 11.

### A7 — The change is not relevant (at step 11)

1. The officer chooses "Dismiss". [CAS-02]
2. The system refuses a dismissal without a reason from the list. [CAS-02]
3. The officer chooses a reason. [CAS-02]
4. The system shows the case as dismissed with its reason, removes it from the open list and writes an audit event. [CAS-02, AUD-01]

The use case ends.

### A8 — Dismissed by mistake (at step 1)

1. The officer opens the tab "Dismissed" and opens the change. [CAS-02]
2. The officer chooses "Move back to triage". [CAS-02]
3. The system puts the case back in "Needs triage", and the audit trail shows both moves. [CAS-02, AUD-01]

The flow rejoins at step 3.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-06.1 Triage a change to an owner | Basic | CAS-S1, CAS-S2, WAT-S2, WAT-S6, WAT-S7 | Verified |
| UC-06.2 From Today to a triaged case | Basic, A1 | CAS-S14 | Verified |
| UC-06.3 See where the feed stands | Basic, A2 | WAT-S1 | Verified |
| UC-06.4 The feed row reads the same everywhere | Basic | WAT-S9 | Verified |
| UC-06.5 A new edition of a standard | Basic, A4 | WAT-S10 | Verified |
| UC-06.6 Library facts stay suggestions | Basic, A5 | WAT-S4 | Verified |
| UC-06.7 Dismiss and restore | Basic, A6, A7, A8 | CAS-S2, CAS-S3 | Verified |
| UC-06.8 Ask for a source | Basic, A3 | WAT-S8 | Defined |
