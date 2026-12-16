# UC-12 — Work together

| | |
|---|---|
| Primary actor | Contributor |
| Supporting actors | Owner, Schedule, Mail relay |
| Goal | Bring the right people into a record and keep them told |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a contributor opens a case that they can read.

1. The contributor writes a comment that mentions a colleague. [COL-01]
2. The system stores the comment against the case by its kind and its id, and keeps the text out of every log, audit value and outbox event. [COL-01]
3. The system tells the mentioned colleague once, with a link to the case, when their roles can read the case. [COL-01, COL-02]
4. The contributor adds a person and a team as participants of the case. [COL-04]
5. The system records each participant with the person who added them, and writes an audit event that holds ids only. [COL-04, AUD-01]
6. The system tells the person, and each active member of the team who can read the case, once. [COL-02, COL-04]
7. The participant opens My work and finds the case, their own comments and their mentions, limited to the records that they can read. [COL-01, HOM-05]
8. The system gives the participant no permission because they take part. [COL-04]
9. The participant chooses "Leave", and the system ends the participation with the time and the person, writes an audit event and keeps the participation in the history. [COL-04, AUD-01]

The use case ends when the people who take part know about the record, and each one has left when their part is done.

## Alternative flows

### A1 — Take part in a register entry (at step 4)

1. A person who holds `register.edit` adds a person or a team to the register entry of an obligation, and the system makes the entry if it does not exist, with its own audit event. [COL-04, AUD-01]
2. The system refuses the add from a contributor who does not hold `register.edit`, and names the permission. [COL-04]

The flow rejoins at step 5.

### A2 — A participant is refused (at step 4)

1. The system refuses a person who already takes part, a person who is not an active member, an unknown team, a member whose roles cannot read the record, and an add over the maximum. [COL-04]
2. The system refuses an add to a closed case and to a record that does not exist. [COL-04]

The flow rejoins at step 4.

### A3 — Remove another participant (at step 9)

1. A contributor who holds `cases.contribute` removes another participant from the case, and the system writes an audit event. [COL-04, AUD-01]
2. The system refuses the removal of another participant by a person who cannot edit the record. [COL-04]

The use case ends.

### A4 — Mentions are muted (at step 3)

1. The colleague has switched mentions off, and the system sends them no notification and no mail. [COL-02]
2. The comment still lists the mention, and the next mention after they switch mentions on again reaches them, with no replay of the muted one. [COL-02]

The flow rejoins at step 4.

### A5 — A due date comes near (at step 7)

1. The schedule starts the reminder jobs at the send hour in the organisation's time zone. [COL-02]
2. The system reminds the people who triage of a case that waits for triage, the owner of an action due within the lead days, and the owners of a next review, once a day, in their language, in the product and through the mail relay. [COL-02]

The flow rejoins at step 7.

### A6 — An action is overdue (at step 7)

1. The schedule starts the escalation job at the send hour in the organisation's time zone. [COL-02]
2. The system tells the owner of the action, the heads of the departments of the owner's teams and the holders of the escalation role, once, when the action is overdue by the threshold. [COL-02]
3. The system sends the escalation also to a person who switched reminders off. [COL-02]

The flow rejoins at step 7.

### A7 — The weekly digest (at step 7)

1. The schedule starts the digest job on the organisation's digest day. [COL-02]
2. The system sends each member one mail through the mail relay, in their language, with their open items as My work counts them, and sends nothing to a member with nothing open. [COL-02]

The flow rejoins at step 7.

### A8 — An obligation that people work on changes (at step 7)

1. A person or an independent agent confirms a link from a change to an obligation, or a new version of the obligation applies. [COL-02]
2. The system tells the owners and the participants of the obligation once each, in their language, and never the person who confirmed, a person who cannot read it or a person who is not active. [COL-02]
3. The notification holds the library title and a link, and no text of the organisation. [COL-02]

The flow rejoins at step 7.

### A9 — Follow a library record (at step 1)

1. A member follows an obligation of the library. [COL-03]
2. The system tells the member when a new version applies, once also when the member takes part in the obligation. [COL-02, COL-03]
3. The member stops following, and the next change sends them nothing. [COL-03]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-12.1 Comment, mention and take part in a case | Basic | COL-S1, COL-S5, COL-S9, COL-S12 | Verified |
| UC-12.2 Take part in a register entry | Basic, A1 | COL-S6, COL-S7 | Verified |
| UC-12.3 Who can add and remove participants | Basic, A2, A3 | COL-S8, COL-S9 | Verified |
| UC-12.4 Muted mentions, and escalations nobody mutes | Basic, A4, A6 | COL-S13 | Verified |
| UC-12.5 Reminders of a next review | Basic, A5 | COL-S11 | Verified |
| UC-12.6 Reminders, escalation and digest on the organisation's clock | Basic, A5, A6, A7 | COL-S2, COL-S3 | Implemented |
| UC-12.7 Told when an obligation that people work on changes | Basic, A8 | COL-S10 | Implemented |
| UC-12.8 Follow a record | Basic, A9 | COL-S4 | Defined |
