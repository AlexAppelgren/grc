# UC-07 — Work a case to sign-off

| | |
|---|---|
| Primary actor | Owner |
| Supporting actors | Contributor, Approver, Entra ID, Virus scanner |
| Goal | Close the response to a change with assessed impact, completed actions, clean evidence and a second person's sign-off |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when the owner opens a case that is assigned to them.

1. The owner chooses "Start assessment". [CAS-03]
2. The system moves the case to assessing with an empty assessment at version 1, and lists the moves that the case allows. [CAS-03, CAS-08]
3. The owner records whether the change applies, why, what must change, an internal deadline and an effort size, and saves with the version they read. [CAS-03, CAS-08]
4. The owner adds the contributor teams, and the system records each team as a participant of the case. [CAS-03, COL-04]
5. The owner adds actions, each with a title, an owner and a due date. [CAS-04]
6. The system lists the actions and moves the case to implementing. [CAS-04]
7. The owners of the actions complete them. [CAS-04]
8. The owner attaches evidence as a file, a link or a reference to an internal document. [CAS-05]
9. The system stores the file with its content hash and keeps it hidden until the virus scanner finds it clean. [CAS-05]
10. The owner chooses "Request sign-off". [CAS-06]
11. The system checks that no action is open and that at least one piece of evidence is clean, moves the case to "Waiting for sign-off", locks the actions and tells the approvers. [CAS-04, CAS-06, COL-02]
12. An approver who did not request the sign-off chooses "Sign off and close". [CAS-06]
13. Entra ID confirms a fresh sign-in under the step-up authentication context. [CAS-06]
14. The system closes the case, writes an audit event that names the step-up, and changes no library row and no register row. [CAS-06, AUD-01]
15. A member chooses "Show case file", and the system shows the change, the "So what?", the assessment, the actions with their completion, the evidence with its hashes, the sign-off with both people, and every date. [CAS-07]
16. The member exports the case file, and the system makes a document with the same content whose download checks the permission. [CAS-07]

The use case ends when a second person has signed off the case and its case file stands alone.

## Alternative flows

### A1 — The why is missing (at step 3)

1. The system refuses an assessment without a why and stores nothing. [CAS-03]
2. The owner writes the why. [CAS-03]

The flow rejoins at step 3.

### A2 — Someone saved first (at step 3)

1. The system refuses a save that names an old version and merges nothing. [CAS-08]
2. The owner reloads the assessment and saves again. [CAS-08]

The flow rejoins at step 3.

### A3 — A contributor gives input (at step 3)

1. A contributor saves input to the assessment. [CAS-03]
2. The system refuses the answer "does not apply" from a person who does not work cases, and names the permission. [CAS-03]

The flow rejoins at step 3.

### A4 — The change does not apply (at step 3)

1. The owner saves the answer "does not apply" with a why. [CAS-03]
2. The system closes the case with a reason of the kind "not applicable". [CAS-03]
3. The owner can choose "Move back to triage" later, and the system puts the case back in "Needs triage". [CAS-02, CAS-03]

The use case ends.

### A5 — No work is necessary (at step 1)

1. The owner chooses "No action" with a reason from the list and an optional note. [CAS-02]
2. The system refuses a reason of the kind "signed off", because that close needs a second person. [CAS-02, CAS-06]
3. The system closes the case on the owner's word, keeps the note on the case, and writes an audit event with the reason and without the note. [CAS-02, AUD-01]
4. The owner can choose "Move back to triage", and the case history keeps both moves. [CAS-02]

The use case ends.

### A6 — The teams change while the owner works (at step 4)

1. A colleague adds another team to the case while the owner has the assessment open. [CAS-03, COL-04]
2. The owner removes one team, and the system removes only that team, because each team is added or removed by its own call and never as a list. [CAS-03, COL-04]
3. The case file shows that the removed team took part until its removal. [CAS-03, CAS-07]

The flow rejoins at step 5.

### A7 — An action is refused (at step 5)

1. The system refuses an action without a title, or for an owner who is not an active member. [CAS-04]
2. The owner corrects the action. [CAS-04]

The flow rejoins at step 5.

### A8 — An action is not necessary (at step 7)

1. The owner removes an action. [CAS-04]
2. The system takes it out of the list and out of the count of open actions, and keeps the row with the person who removed it for the case file. [CAS-04, CAS-07]

The flow rejoins at step 7.

### A9 — The file is refused (at step 8)

1. The system refuses a file over the size limit or of a type outside the allowed list, and stores nothing. [CAS-05]
2. The owner attaches another file. [CAS-05]

The flow rejoins at step 8.

### A10 — The file is infected (at step 9)

1. The virus scanner finds the file infected. [CAS-05]
2. The system deletes the bytes of the file, and the file never downloads and never counts as evidence. [CAS-05]

The flow rejoins at step 8.

### A11 — Someone reads a file (at step 9)

1. A member who can read cases downloads a clean file. [CAS-05]
2. The system streams the file through the API after it checks the permission, and writes an audit event for the download. [CAS-05, AUD-01]

The flow rejoins at step 10.

### A12 — The case is not ready for sign-off (at step 11)

1. The system refuses the request while an action is open, and then while no clean evidence exists. [CAS-06]

The flow rejoins at step 7.

### A13 — The actions are locked (at step 11)

1. A person adds, changes or removes an action while the case waits for sign-off, whatever its sub-status. [CAS-04]
2. The system refuses the change and still lists the actions. [CAS-04]

The flow rejoins at step 12.

### A14 — The requester tries to sign off (at step 12)

1. The system refuses the sign-off by the person who requested it, also when that person can sign off. [CAS-06]
2. The screen tells the requester that a second person must sign off. [CAS-06]

The flow rejoins at step 12.

### A15 — No fresh step-up (at step 13)

1. The system refuses the sign-off without a fresh Entra ID sign-in under the authentication context. [CAS-06]
2. The approver signs in again with Entra ID. [CAS-06]

The flow rejoins at step 13.

### A16 — The approver sends the case back (at step 12)

1. The approver chooses "Send back" with a note. [CAS-06]
2. The system moves the case back to implementing, unlocks the actions and keeps the note in the audit trail. [CAS-06, CAS-08, AUD-01]

The flow rejoins at step 7.

### A17 — A move that the case does not allow (at step 2)

1. A client asks for a move that the guards do not allow from the category of the case, such as a sign-off from assessing. [CAS-08]
2. The system refuses the move, and the case stays as it was. [CAS-08]

The flow rejoins at step 3.

### A18 — A sub-status (at step 3)

1. The owner sets a sub-status that an administrator added inside the category, such as "Waiting for legal". [VOC-04]
2. The system applies the guards of the category, and shows the label of the sub-status in the tone of the category. [CAS-08, VOC-04]

The flow rejoins at step 3.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-07.1 Assess, act, give evidence and sign off | Basic | CAS-S4, CAS-S6, CAS-S7, CAS-S8, CAS-S10, CAS-S11, CAS-S15 | Verified |
| UC-07.2 The assessment is guarded | Basic, A1, A2, A3, A4 | CAS-S4, CAS-S5 | Verified |
| UC-07.3 Close a case that needs no work | Basic, A5 | CAS-S19 | Verified |
| UC-07.4 The contributor teams are participants | Basic, A6 | CAS-S17 | Implemented |
| UC-07.5 Actions are owned and kept | Basic, A7, A8, A13 | CAS-S6 | Verified |
| UC-07.6 Evidence is checked before it counts | Basic, A9, A10, A11 | CAS-S7 | Verified |
| UC-07.7 Four eyes on the sign-off | Basic, A12, A14, A15, A16 | CAS-S8, CAS-S9, CAS-S10, CAS-S18 | Verified |
| UC-07.8 Moves and sub-statuses | Basic, A17, A18 | CAS-S12, CAS-S13 | Verified |
