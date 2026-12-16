# UC-03 — Change the regulatory scope

| | |
|---|---|
| Primary actor | Compliance officer |
| Supporting actors | Approver, Entra ID |
| Goal | Make the markets, licences and scope items the bank is under match reality, with a second person's approval |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a compliance officer who holds `footprint.request` opens the regulatory scope page.

1. The system shows each dimension with its chosen terms, each country as operating, watching or not followed, the scope items in scope, and the request that waits for a decision. [FP-01, FP-04]
2. The compliance officer chooses "Propose a change" and selects the terms to add and the terms to remove. [FP-02]
3. The system counts the obligations and the open cases that the change hides and reveals, with the one matching rule, and shows the preview. [FP-01, FP-02]
4. The compliance officer sends the change for approval. [FP-02]
5. The system stores the request as "Waiting for approval", changes no term, and writes an audit row. [FP-02, AUD-01]
6. An approver who holds `footprint.approve` opens the request, and the system counts its preview again against the library of today. [FP-02]
7. The approver approves the request after a fresh Entra ID sign-in under the authentication context. [FP-02, ID-06]
8. The system writes each term with a history row and an audit event that names the request and the step-up event, and keeps on the request the counts it was decided against. [FP-02, AUD-01]
9. The system decides again whether the change of each open case is inside the new scope. [FP-03]
10. The feed, the inventory, the roadmap and the briefing show only what the new scope holds. [FP-03]

The use case ends when the new scope decides what every surface shows.

## Alternative flows

### A1 — The requester approves (at step 7)

1. The system refuses the approval of the person who asked for the change with `four_eyes_violation`, and the check constraint of the database refuses the row too. [FP-02]
2. A second person who holds `footprint.approve` opens the request. [FP-02]

The flow rejoins at step 7.

### A2 — The only approver (at step 7)

1. The requester is the only active member who holds `footprint.approve`, and `FOOTPRINT_SOLE_APPROVER_ALLOWED` is on. [FP-02]
2. The requester approves with a fresh Entra ID sign-in, and the system marks the request `sole_approver` and audits it. [FP-02]

The flow rejoins at step 8.

### A3 — No fresh step-up (at step 7)

1. The system refuses an approval without a fresh step-up with `step_up_required`, and nothing changes. [FP-02, ID-06]
2. The approver signs in again with Entra ID under the authentication context. [ID-06]

The flow rejoins at step 7.

### A4 — Another request waits (at step 4)

1. The system refuses a second request while one waits with `request_pending`, and the database refuses the row on its own. [FP-02]

The use case ends.

### A5 — Two decisions at the same time (at step 7)

1. The requester withdraws the request, or a second approver approves it, at the same moment. [FP-02]
2. The system lets exactly one decision land, answers the other with `invalid_transition`, and writes one history row and one audit event per term. [FP-02]

The flow rejoins at step 8.

### A6 — Rejected or withdrawn (at step 6)

1. The approver rejects the request with a note, or the requester withdraws it. [FP-02]
2. The system keeps the scope as it was, keeps on the request the counts it was decided against, and declines each scope item the request asked for. [FP-02]

The use case ends.

### A7 — A standard to follow (at step 2)

1. The compliance officer adds a term of the opt-in dimension "Standards followed". [FP-01, INV-08]
2. The system shows that the change reveals the conformance obligation of the standard, and that an empty opt-in dimension matches no standard. [FP-01, FP-02]

The flow rejoins at step 4.

### A8 — Operate in a country (at step 2)

1. The compliance officer turns on a country in the jurisdiction dimension. [FP-04]
2. The system counts the obligations of the other countries that the change hides, and hides no rule of the European Union that reaches the country. [FP-01, FP-04]
3. After the approval, the country reads as operating, and when a later request takes it out, a country that the organisation watches reads as watching again. [FP-04]

The flow rejoins at step 4.

### A9 — Watch a market (at step 2)

1. The compliance officer switches "Watching" on for a country where the organisation does not operate. [FP-04]
2. The system writes one watched-market row and one audit event that holds the key only, with no second person and no step-up, and hides nothing. [FP-04, AUD-01]
3. A member chooses "Markets we watch" in the inventory or the watch feed and sees only what watching adds, each record with its market. [FP-04, FP-03]

The use case ends.

### A10 — Scope from the register facts (at step 2)

1. The compliance officer reads the terms that the public register facts of the legal entities suggest, each line with the company and the register line behind it. [FP-05]
2. The compliance officer adds the suggestions, with the exclusions of each company, to the request. [FP-05]
3. The system refuses a company line that names no active legal entity or a dimension that a company scope does not narrow, and stores nothing. [FP-05]

The flow rejoins at step 3.

### A11 — No permission for the page (at step 1)

1. A member who holds neither `footprint.request` nor `footprint.approve` finds no "Regulatory scope" entry, and the page they open directly names the permission they lack. [FP-02]
2. An approver who holds `footprint.approve` only sees the scope and no action to propose a change. [FP-02]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-03.1 A scope change approved by a second person | Basic | FP-S1, FP-S2 | Verified |
| UC-03.2 Every surface follows the new scope | Basic | FP-S4, FP-S5 | Verified |
| UC-03.3 The requester cannot approve | Basic, A1 | FP-S2, FP-S3 | Verified |
| UC-03.4 An approval needs a fresh step-up | Basic, A3 | FP-S2, FP-S18 | Verified |
| UC-03.5 One request and one decision at a time | Basic, A4, A5 | FP-S6 | Implemented |
| UC-03.6 A change rejected or withdrawn | Basic, A6 | FP-S2, FP-S3 | Verified |
| UC-03.7 A standard to follow | Basic, A7 | FP-S16, FP-S17 | Implemented |
| UC-03.8 Operate in a country | Basic, A8 | FP-S8, FP-S9, FP-S11 | Implemented |
| UC-03.9 Watch a market | Basic, A9 | FP-S10 | Verified |
| UC-03.10 What watching adds | Basic, A9 | FP-S11, FP-S14, FP-S15 | Implemented |
| UC-03.11 Scope from the register facts | Basic, A10 | FP-S20, FP-S21 | Verified |
| UC-03.12 The page for those who hold the permissions | Basic, A11 | FP-S7 | Verified |
