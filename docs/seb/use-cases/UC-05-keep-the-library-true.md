# UC-05 — Keep the library true

| | |
|---|---|
| Primary actor | Confirming agent |
| Supporting actors | Library editor, Schedule, Entra ID, Gemini, Regulator source |
| Goal | Let only proposals that a second, independent principal approved into the shared library |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when the worker's schedule finds the `library-confirmer` due and opens its run.

1. The confirming agent reads the waiting proposals of the shared queue through the route a person reads, each with its source beside the difference. [PRO-01, PRO-03]
2. The confirming agent reads the record that each proposal changes, and asks the source gateway for the pages that the proposal cites. [PRO-01, AGT-07]
3. The confirming agent decides with Gemini and logs the model call under its own run. [AGT-01, AUD-02]
4. The confirming agent approves, as filed, a proposal that an agent of another definition filed, and names the model call behind the decision. [PRO-02, AUD-02]
5. The system checks that the approver is a different principal of a different definition, then applies the payload as a new version with its effective date, with the audit row, the outbox row and the search index update in one transaction. [PRO-02, INV-04, AUD-01]
6. The system marks the record as machine-confirmed, with the names of the proposing agent and the confirming agent, and never as verified by a person. [PRO-02, INV-06]
7. The confirming agent closes the run with the proposals that it decided. [AGT-01]
8. A member reads the new version under "Library updates" and chooses "Show what changed". [PRO-03, INV-04]

The use case ends when each proposal that the agent can decide is approved or rejected, and the library holds only what was approved.

## Alternative flows

### A1 — The agent rejects (at step 4)

1. The confirming agent rejects the proposal with a reason from the rejection reason list, a note and the model call behind the decision. [PRO-01, AUD-02]
2. The system refuses a rejection without a reason, records the rejection with its reason for the proposer, and changes nothing in the library. [PRO-01, AUD-01]

The flow rejoins at step 7.

### A2 — The same principal or definition (at step 5)

1. The system refuses an approval by the proposing principal, by another principal of the same definition, or by a principal that the same person registered, with `four_eyes_violation`. [PRO-02]
2. The check constraint of the database refuses the row on its own, and a reviewing principal bound to no agent gets `agent_not_bound`. [PRO-02]

The flow rejoins at step 7.

### A3 — A person has to decide (at step 5)

1. The system refuses the agent's approval of a flagged proposal with `risk_flagged`, and of a correction or a kind that a person decides with `person_review_required`, and the proposal stays open. [PRO-02, AGT-07]
2. The confirming agent may still reject a flagged proposal with a reason. [PRO-02]

The flow rejoins at step 7.

### A4 — A library editor decides (at step 1)

1. A library editor of SEB's library team opens the queue in the console and reads the source beside the difference. [PRO-03]
2. The library editor corrects the scope or the wording, with a fresh source for each changed field. [PRO-02]
3. The library editor approves after a fresh Entra ID sign-in under the authentication context, and the system keeps the proposed and the applied payload. [PRO-02, ID-06]
4. The system refuses the approval of the editor who filed the proposal with `four_eyes_violation`, and an approval without a fresh step-up with `step_up_required`. [PRO-02, ID-06]

The flow rejoins at step 5.

### A5 — Approve all (at step 1)

1. A library editor chooses "Approve all" and confirms with one fresh Entra ID step-up. [PRO-02, ID-06]
2. The worker approves each waiting proposal through its own approval, and leaves out the editor's own proposals, the flagged proposals and the batches. [PRO-02]
3. The system stops the run when the editor's session ends, and the queue shows how many were approved and how many were refused. [PRO-02]

The flow rejoins at step 8.

### A6 — A batch (at step 1)

1. A library editor asks one of the library team's agents to re-tag library records, and the agent files one batch proposal. [AGT-05, PRO-04]
2. The library editor reads the preview of each row before and after, and approves the batch whole or row by row with a fresh step-up. [PRO-04, ID-06]
3. The system changes the approved rows only and records one audit event with the outcome of each row. [PRO-04, AUD-01]

The flow rejoins at step 8.

### A7 — A write outside the door (at step 5)

1. A machine principal that holds every scope, or an administrator who holds every permission of the organisation, writes to a library route, and the system answers 403 or has no such route. [PRO-01]
2. The database trigger refuses each library write that does not come through an approved proposal or the re-verification stamp. [PRO-01]

The use case ends.

### A8 — Re-verified against the source (at step 8)

1. A library editor re-verifies a record against its source. [INV-06]
2. The system changes only the last-verified date and the verifier, and the record now reads as verified by that person. [INV-06]

The use case ends.

### A9 — The library's rules refuse the payload (at step 5)

1. The system refuses, at filing or at approval, text of a licensed standard, a second conformance obligation of a standard, a standard term on the obligation of a law, an instrument whose regime is not a term of the regime dimension, and a jurisdiction term, each with its own code, and writes nothing. [INV-08, INV-01, FP-01, FP-04]

The flow rejoins at step 7.

### A10 — The library baseline (at step 1)

1. The worker files the library baseline through the queue: new instruments first, their summaries, their duties when the instrument is in the library, the provisions that the duties cite, and corrections, each with a source for each field. [PRO-01, INV-01, INV-02, INV-03, INV-09]
2. The system refuses an agent's approval of a provision or a summary with `person_review_required`. [PRO-02, INV-09]
3. A library editor approves each proposal after a fresh Entra ID step-up. [PRO-02, ID-06]

The flow rejoins at step 5.

### A11 — Translations (at step 1)

1. The worker's translator files one proposal for each regulation, with its title and its summary in each other content language, from one logged model call. [INV-05, I18N-01, AUD-02]
2. The system refuses an agent's approval of it with `person_review_required`. [PRO-02]
3. A library editor approves it after a fresh Entra ID step-up, and the system labels each new row as a machine translation. [PRO-02, INV-05]

The flow rejoins at step 8.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-05.1 The confirming agent approves another agent's proposal | Basic | PRO-S13, AGT-S15, INV-S14, PRO-S3, PRO-S7 | Verified |
| UC-05.2 The agent rejects with a reason | Basic, A1 | PRO-S9 | Verified |
| UC-05.3 Four eyes between principals | Basic, A2 | PRO-S14, AGT-S15 | Verified |
| UC-05.4 A person decides what an agent may not | Basic, A3, A4 | PRO-S23, PRO-S3, PRO-S4, PRO-S5, PRO-S7, PRO-S17 | Verified |
| UC-05.5 Approve all | Basic, A5 | PRO-S18, PRO-S17 | Verified |
| UC-05.6 A batch decided row by row | Basic, A6 | AGT-S7, PRO-S8 | Verified |
| UC-05.7 No other door into the library | Basic, A7 | PRO-S2 | Verified |
| UC-05.8 The re-verification stamp | Basic, A8 | INV-S8, INV-S14 | Verified |
| UC-05.9 The library's rules refuse the payload | Basic, A9 | PRO-S10, PRO-S11, INV-S12, FP-S12 | Implemented |
| UC-05.10 The library baseline through the queue | Basic, A10 | PRO-S16, PRO-S20, PRO-S21, INV-S16 | Implemented |
| UC-05.11 Translations through the queue | Basic, A11 | PRO-S19 | Verified |
