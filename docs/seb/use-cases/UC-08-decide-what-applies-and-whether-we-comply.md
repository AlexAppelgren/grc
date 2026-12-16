# UC-08 — Decide what applies and whether we comply

| | |
|---|---|
| Primary actor | Compliance officer |
| Supporting actors | Owner, Approver, Entra ID, Gemini, Own agent |
| Goal | Hold, per legal entity, whether each obligation applies and whether the bank complies, with reasons |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a compliance officer opens an obligation in the inventory.

1. The system shows, for each legal entity that the obligation spans, the answer to "Does it apply?" with its reason, and the compliance status only where the answer is "Applies". [REG-01, REG-02]
2. The officer, who holds `applicability.approve`, opens "Does it apply to" a company, chooses an answer and writes a reason. [REG-01]
3. The system asks the officer to confirm the answer in a dialog, and stores nothing before they confirm. [REG-01]
4. The officer confirms the answer. [REG-01]
5. The system stores the answer and its reason at once, with no second approver and no step-up, and writes one audit event with the person, the value before and after, and the reason. [REG-01, AUD-01]
6. The owner records for each legal entity the compliance status, a status note, the risk, the owner, the process, the system, where the evidence is and the next review, with the version they read. [REG-02]
7. The system stores the row of each entity at its next version, and shows the worse of the entity statuses as the pill of the obligation. [REG-02]
8. The owner writes "How we read this rule", and the system stores it as the next version and keeps the earlier one readable with its author and date. [REG-04]
9. The owner links the internal items that handle the obligation, such as a policy or a control, each with its kind and its external reference. [REG-05]
10. The system lists the linked items under "How we handle it" and gives them through the API to the other systems of the organisation. [REG-05]

The use case ends when each legal entity has an answer with a reason and, where the obligation applies, a compliance status.

## Alternative flows

### A1 — The officer cancels (at step 4)

1. The officer cancels the dialog, and the system stores nothing and writes no audit event. [REG-01]

The flow rejoins at step 2.

### A2 — No right to decide (at step 2)

1. A member without `applicability.approve` sets an answer, and the system refuses it, names the permission and stores nothing. [REG-01]

The use case ends.

### A3 — The obligation does not apply (at step 5)

1. The system shows "Does not apply" with its reason, and keeps the compliance status unchanged and readable in the history. [REG-01, REG-02]
2. When the officer sets "Applies" again later, the system shows the earlier status and its gaps, because nothing was deleted. [REG-01, REG-02, REG-03]

The flow rejoins at step 6.

### A4 — Gemini drafts the reason (at step 2)

1. The officer chooses "Draft with AI". [REG-01]
2. The system sends Gemini the chosen answer, the register facts of the company's licences and the library facts of the regulation and the obligation, and no name and no text that a person typed. [REG-01]
3. The system shows the draft with the AI label and logs the model call as a draft in the officer's name, and the log row reads confirmed in their name when they set the answer. [REG-01, AUD-02]

The flow rejoins at step 3.

### A5 — No draft is possible (at step 2)

1. The officer chooses "Draft with AI" when the AI features are off, or on an obligation of the organisation's own or under a standard. [REG-01]
2. The system refuses the draft and asks no model. [REG-01, REG-08]
3. The officer writes the reason. [REG-01]

The flow rejoins at step 3.

### A6 — Decide for a whole company (at step 1)

1. The officer opens "What applies" and picks a company. [REG-01]
2. The system lists the regulations that the company's own scope keeps in span, with the number of obligations that apply, do not apply and wait for an answer, and offers no rule that the company's exclusions remove. [REG-01, FP-05]
3. The officer chooses "Decide" on one regulation, on the rows they ticked or on all of them, with one answer and one reason, and confirms. [REG-01]
4. The system starts one run and writes one audit event for the decision, and the worker sets each row that nobody answered through the same logic, with an audit event for each row. [REG-01, AUD-01]
5. The system never changes a row that a person answered, and shows the progress of the run until it ends. [REG-01]

The flow rejoins at step 6.

### A7 — Someone saved first (at step 6)

1. The system refuses a save that names an old version and merges nothing. [REG-02]
2. The owner reloads the row and saves again. [REG-02]

The flow rejoins at step 6.

### A8 — We do not comply (at step 7)

1. The owner chooses "Record a gap" with an owner, a severity, a target date and a remediation plan. [REG-03]
2. The system refuses a gap where the answer is "Does not apply". [REG-01, REG-03]
3. The system shows the status, the severity and the source of the gap as pills, and shows its target date on the roadmap as "Our deadline". [REG-03, HOM-03]
4. The owner starts the remediation, and the gap reads "Remediating". [REG-03]

The flow rejoins at step 8.

### A9 — The officer accepts the risk (at step 7)

1. The officer chooses "Accept the risk" on an open gap, with a reason from the list. [REG-03]
2. The system shows the gap as waiting for approval and does not change its status. [REG-03]
3. The system refuses the approval by the person who asked for it. [REG-03]
4. A different holder of `risk.accept.approve` approves after a fresh Entra ID sign-in under the step-up authentication context. [REG-03]
5. The system shows the gap as "Risk accepted" and writes an audit event with both people and the step-up. [REG-03, AUD-01]

The flow rejoins at step 8.

### A10 — A recurring duty (at step 5)

1. When the answer becomes "Applies", the system schedules the first occurrence of each recurring duty of the obligation. [REG-07]
2. The roadmap shows the occurrence as "Our deadline". [REG-07, HOM-03]
3. The owner completes the occurrence, and the system schedules the next one in the organisation's time zone. [REG-07]

The flow rejoins at step 6.

### A11 — A standard and its Statement of Applicability (at step 5)

1. The officer sets "Applies" for a legal entity on the conformance obligation of a standard, and the entity then follows the standard. [REG-01, REG-08]
2. The officer pastes the clauses and controls that the entity works with as units, each with the organisation's own reference and in its own words. [REG-08]
3. The system shows a dry run, and refuses duplicate references, lines that are too long, a unit for an entity that does not follow the standard and a unit under an obligation that is not a standard. [REG-08]
4. The officer confirms the units and their answers in one call, up to the configured maximum of rows. [REG-01, REG-08]
5. The system stores each unit with its answer, its reason and an audit event, indexes none of it, sends none of it to a model, and later refuses to rename a unit that has history. [REG-08, AUD-01]
6. The officer filters the register by the standard and the entity, and the system shows the Statement of Applicability with the reference, title, answer, reason, status, person and date of each unit. [REG-08]

The flow rejoins at step 6.

### A12 — An obligation of the organisation's own (at step 1)

1. The system shows an obligation that the organisation's own agent proposed and a second person approved as "Private to us". [OWN-04]
2. The officer sets its answer and the owner sets its compliance status per legal entity, as for a shared obligation. [REG-01, REG-02, OWN-04]
3. The own agent files the controls of the obligation as proposals of linked internal items of the control kind. [OWN-05]
4. An approver with `private_records.approve` approves each control after a fresh Entra ID sign-in, and the system links it on the register entry. [OWN-05, REG-05]
5. The system puts nothing written on the obligation into the search index or into a model input. [OWN-04]

The flow rejoins at step 8.

### A13 — Yearly attestation and waivers (at step 7)

1. The system shows the owner an obligation as due for attestation one year after the last attestation, and the roadmap shows the date. [REG-06]
2. The owner attests the obligation, and the system records the person, the date and the status attested to. [REG-06]
3. A waiver is granted for a gap with an expiry date, and the gap is open again when the waiver expires. [REG-06]

The flow rejoins at step 8.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-08.1 Decide whether it applies and record whether we comply | Basic | REG-S1, REG-S3, REG-S7, REG-S8 | Verified |
| UC-08.2 One confirmed person decides, and nothing is lost | Basic, A1, A2, A3 | REG-S1, REG-S2, REG-S4 | Verified |
| UC-08.3 Gemini drafts the reason | Basic, A4, A5 | REG-S23 | Verified |
| UC-08.4 Decide what the licences of a company bring in | Basic, A6 | REG-S18, REG-S19, REG-S20, REG-S22 | Verified |
| UC-08.5 Two people save the same row | Basic, A7 | REG-S11 | Implemented |
| UC-08.6 Gaps and the acceptance of a risk | Basic, A8, A9 | REG-S5, REG-S6 | Verified |
| UC-08.7 Recurring duties | Basic, A10 | REG-S10 | Verified |
| UC-08.8 The Statement of Applicability | Basic, A11 | REG-S12, REG-S13, REG-S14, REG-S15, REG-S16 | Verified |
| UC-08.9 The organisation's own obligations | Basic, A12 | REG-S17 | Implemented |
| UC-08.10 Attestation and waivers | Basic, A13 | REG-S9 | Defined |
