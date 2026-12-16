# UC-14 — Research our own regulations

| | |
|---|---|
| Primary actor | Compliance officer |
| Supporting actors | Approver, Own agent, Entra ID, Regulator source, Gemini |
| Goal | Bring a regulation the shared library does not cover into the bank's own records |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a compliance officer who holds `footprint.request` finds that the shared library does not cover a regulation SEB is under.

1. The compliance officer asks for a scope item on the regulatory scope page, with a name, a jurisdiction, a regime term, an official reference and the address of a public https page. [OWN-01]
2. The system stores the request as "Waiting for approval" with the item as requested, and changes no term of the scope. [OWN-01, FP-02]
3. An approver who holds `footprint.approve` approves the request after a fresh Entra ID sign-in under the authentication context. [OWN-01, FP-02, ID-06]
4. The system puts the item in the regulatory scope with a history row and an audit event that names the approver and the step-up event, and widens no term. [OWN-01, AUD-01]
5. The system opens one research request for the organisation's own agent that names the item, and the worker opens its run with no machine principal. [OWN-02, AGT-05, AGT-06]
6. The own agent gets the name, the official reference and the address of the item as untrusted input, and reads the public pages through the source gateway. [OWN-02, AGT-07]
7. The own agent reports the instrument and its obligations, each fact with the page it came from. [OWN-02]
8. The system files each finding as a proposal of the organisation's own, with the flags of the pages it cites, in the organisation's own queue and never in the shared queue. [OWN-02, OWN-03, INV-07]
9. An approver who holds `private_records.approve` approves each proposal after a fresh Entra ID step-up. [OWN-03, ID-06]
10. The system writes the record of the organisation's own, and the audit row names the approver and, as proposer, the agent of the run. [OWN-03, INV-07, AUD-01]
11. The inventory lists the record beside the shared library, labelled "Private to us", and no search index, model or agent access entry reads it. [OWN-04, INV-07]

The use case ends when the regulation is in the organisation's inventory, private to the organisation.

## Alternative flows

### A1 — The requester approves (at step 3)

1. The system refuses the approval of the person who asked for the item with `four_eyes_violation`. [OWN-01, FP-02]

The flow rejoins at step 3.

### A2 — No fresh step-up (at step 3)

1. The system refuses an approval without a fresh step-up with `step_up_required`, and the item stays requested. [OWN-01, ID-06]

The flow rejoins at step 3.

### A3 — A machine asks (at step 1)

1. The system refuses each machine principal that asks for, approves or edits a scope item, and stores nothing. [OWN-01]

The use case ends.

### A4 — Already ours (at step 8)

1. The system refuses a finding of an instrument whose official reference the organisation already holds as its own record with `already_in_our_library`, and stores nothing for it. [OWN-02]

The flow rejoins at step 9.

### A5 — A finding against the shared library (at step 8)

1. The system refuses a finding that names a shared library record, or a kind other than a new instrument or a new obligation, and writes nothing. [OWN-02, AGT-04]

The flow rejoins at step 9.

### A6 — A malformed finding (at step 8)

1. The system refuses a finding whose flags are not a list of at most 50 keys of 1 to 40 characters as `invalid_runner_event`, and files nothing for it. [OWN-02, AGT-07]

The flow rejoins at step 9.

### A7 — Approval refused (at step 9)

1. The system answers 403 to a member without `private_records.approve`, `four_eyes_violation` to the proposer, and `step_up_required` to an approval without a fresh step-up. [OWN-03, ID-06]
2. The system refuses each agent and each machine principal on the approve and reject routes. [OWN-03]

The flow rejoins at step 9.

### A8 — Rejected (at step 9)

1. The approver rejects the proposal with a reason, and the system refuses a rejection without one. [OWN-03]
2. The system records the rejection and writes no record. [OWN-03, AUD-01]

The use case ends.

### A9 — Decide and control the obligation (at step 11)

1. A compliance officer decides, per legal entity, whether the obligation applies and whether the organisation complies, as for a shared obligation. [OWN-04, REG-01, REG-02]
2. The own agent files the controls of the obligation as proposals of linked internal items of the control kind. [OWN-05, REG-05]
3. An approver who holds `private_records.approve` approves each control after a fresh Entra ID step-up, and the control is linked to the register entry of the obligation. [OWN-05, OWN-03]

The use case ends.

### A10 — The shared library catches up (at step 11)

1. The shared library later approves an instrument with the same official reference. [OWN-04]
2. The record of the organisation's own, its register rows and its label stay as they are, and nothing links or merges them. [OWN-04]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-14.1 From scope item to "Private to us" | Basic | FP-S18, AGT-S16, PRO-S12, PRO-S15, INV-S15 | Verified |
| UC-14.2 The whole journey on the screens | Basic | FP-S19 | Implemented |
| UC-14.3 Our text reaches no model and no index | Basic | INV-S13 | Implemented |
| UC-14.4 A scope item asked for or approved wrongly | Basic, A1, A2, A3 | FP-S18 | Verified |
| UC-14.5 What the own agent may not file | Basic, A4, A5, A6 | AGT-S14, AGT-S16, AGT-S19 | Verified |
| UC-14.6 The own queue refuses or rejects | Basic, A7, A8 | PRO-S12, PRO-S15 | Verified |
| UC-14.7 Decide and control our own obligation | Basic, A9 | REG-S17 | Prepared |
| UC-14.8 The shared library catches up | Basic, A10 | INV-S15 | Verified |
