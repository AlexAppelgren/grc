# UC-13 — Keep the lists without a deploy

| | |
|---|---|
| Primary actor | Administrator |
| Supporting actors | Member, Compliance officer, Library editor, Confirming agent |
| Goal | Change the types, statuses, tags and other lists the screens offer, without a release |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when an administrator who holds `vocab.manage` opens one of the organisation's lists.

1. The system shows each value of the list as its real pill in the current theme, with its usage count. [VOC-02]
2. The administrator adds a value with a label in each content language. [VOC-01, I18N-01]
3. The system checks the value against the list, stores it as a row with an audit row, and marks the list step of the onboarding checklist as done. [VOC-01, TEN-01, AUD-01]
4. The system offers the new value in each picker, filter and agent read of the list, and the API gives its key and kind, never a phrase. [VOC-01]
5. The administrator renames a value in the list, and each record that carries its key shows the new label. [VOC-02]
6. The administrator moves a value to a new place, and the pickers show the new order. [VOC-02]
7. The administrator retires a value after the screen shows how many records use it, and those records still show its label. [VOC-02]
8. The administrator previews the merge of a duplicate value into another value, and confirms it. [VOC-02]
9. The system moves each record that carried the duplicate, retires the duplicate, and writes one audit row with both keys and the count, in one transaction. [VOC-02, AUD-01]

The use case ends when the list offers the values that the organisation needs, and no release of the app was necessary.

## Alternative flows

### A1 — A value that exists or nearly exists (at step 3)

1. The system refuses a value whose key the list already holds, and offers the existing value. [VOC-03]
2. The system asks "Did you mean" with the near match when the new value is close to an existing one. [VOC-03]
3. The administrator uses the existing value, or confirms the new one. [VOC-03]

The flow rejoins at step 3.

### A2 — Create where you use it (at step 2)

1. A member types a value that does not exist in a picker on a record. [VOC-03]
2. The system offers "Create" to a member who holds `vocab.manage`, and "Suggest" to a member who does not. [VOC-03]
3. The administrator adds or declines the suggested value. [VOC-03]

The flow rejoins at step 3.

### A3 — A status inside a fixed category (at step 2)

1. The administrator adds a status under one of the fixed categories of the case workflow. [VOC-04]
2. The system lets the workflow, the reports and the pill tone read only the category. [VOC-04]
3. The system refuses to retire the last status of a category. [VOC-04]

The flow rejoins at step 3.

### A4 — A scale with fixed ordinals (at step 2)

1. The administrator maps each value of the compliance or risk scale to a fixed category. [VOC-05]
2. The system gives each value's key and kind, and the pill tone follows the kind, never the label. [VOC-05]

The flow rejoins at step 3.

### A5 — A reason from a list (at step 4)

1. A person dismisses a case, closes a case or accepts a risk with a reason from the list. [VOC-06]
2. The system stores the reason's key and shows its label, and refuses an unknown key with the keys that are valid. [VOC-06]

The flow rejoins at step 5.

### A6 — A value that the system owns (at step 7)

1. The system lets the administrator rename a system value and keeps its key. [VOC-01]
2. The system refuses to retire a system value. [VOC-01]

The flow rejoins at step 8.

### A7 — A list of the shared library (at step 2)

1. A compliance officer or a library editor proposes a value, a label, a retirement or a merge for a library list. [VOC-07]
2. The system stores a proposal and changes no library row. [VOC-07]
3. A second library editor approves the proposal with a step-up, or a confirming agent of another definition approves it. [VOC-07, PRO-02]
4. The system applies the change and stamps it as confirmed by a person or by the agents that proposed and confirmed it. [VOC-07, PRO-02]
5. For a jurisdiction, the system changes the market term that mirrors it in the same approval, and refuses a new jurisdiction or a merge of two. [VOC-07, ADM-02, FP-04, I18N-01]

The flow rejoins at step 4.

### A8 — Tag many records at once (at step 4)

1. A compliance officer who holds `vocab.manage` chooses records in a list view and a tag. [VOC-08]
2. The system shows a preview of the records and which of them carry the tag already. [VOC-08]
3. The compliance officer confirms, and the system tags each record and writes one audit row with all the records. [VOC-08, AUD-01]

The flow rejoins at step 5.

### A9 — A merge that the system refuses (at step 9)

1. The system refuses the merge of a system value, a merge into a value of another kind, and a merge that would give a record the same value twice. [VOC-01, VOC-02]
2. The system leaves every record as it was when a move fails during the merge. [VOC-02]

The use case ends.

### A10 — Export and import the configuration (at step 9)

1. The administrator exports the organisation's lists, roles, scales and policies in an open format, keyed by keys and stamped with a version. [VOC-09]
2. The administrator imports an export, and the system lists the creations, updates and conflicts before anything changes. [VOC-09]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-13.1 Add a value without a release | Basic | VOC-S1, VOC-S2, TEN-S17 | Verified |
| UC-13.2 Rename, reorder, retire and merge | Basic, A9 | VOC-S3, VOC-S4, VOC-S5 | Verified |
| UC-13.3 No duplicates, and create where you use it | Basic, A1, A2 | VOC-S6, VOC-S7 | Verified |
| UC-13.4 Statuses and scales in fixed categories | Basic, A3, A4 | VOC-S8, VOC-S9 | Verified |
| UC-13.5 Reasons from a list | Basic, A5 | VOC-S10 | Implemented |
| UC-13.6 Values that the system owns | Basic, A6 | VOC-S14 | Verified |
| UC-13.7 Library lists change only by proposal | Basic, A7 | VOC-S11, VOC-S15, ADM-S18 | Verified |
| UC-13.8 Tag many records at once | Basic, A8 | VOC-S12 | Verified |
| UC-13.9 Export and import the configuration | Basic, A10 | VOC-S13 | Defined |
