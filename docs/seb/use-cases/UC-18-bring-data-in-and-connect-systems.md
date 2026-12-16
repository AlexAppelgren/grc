# UC-18 — Bring data in and connect systems

| | |
|---|---|
| Primary actor | Administrator |
| Supporting actors | Integration, Owner |
| Goal | Load existing work and connect SEB's other systems |
| State | Flow Structure Understood |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when an administrator uploads a spreadsheet of the register.

1. The administrator uploads the spreadsheet. [REP-03]
2. The system runs a dry run and lists the rows it would create and update, the conflicts, the near matches and the values that no list holds. [REP-03]
3. The administrator maps each unknown value once to an existing key or a new suggestion, and the system uses that answer for every row with the value. [REP-03]
4. The administrator commits, and the system writes the register rows in one transaction with one audit row that records the import and the mapping. [REP-03, AUD-01]
5. The administrator subscribes another SEB system to kinds of event by their keys, with an address and a signing secret that the system shows once. [INT-01]
6. The system delivers each event from the outbox after its commit, in order per subject, signed over the body, and logs each attempt with its status and response time. [INT-01]
7. The administrator connects SEB's SIEM, and the system streams the audit events in order in the documented format, with record IDs and summaries and no evidence content. [INT-03]
8. The administrator reads the delivery log, and the lag of the stream in system health. [INT-01, INT-03]

The use case ends when the existing work is loaded and SEB's other systems follow what happens.

## Alternative flows

### A1 — The receiving system fails (at step 6)

1. The system tries the delivery again with a longer wait each time and logs each attempt. [INT-01]

The flow rejoins at step 8.

### A2 — The worker stops during delivery (at step 6)

1. The system does not deliver the event again as a new event, so the receiving system can remove duplicates by the event ID. [INT-01]
2. The system applies an inbound callback that arrives twice only once. [INT-01]

The flow rejoins at step 8.

### A3 — A label is renamed (at step 6)

1. An administrator renames the label of a kind of change, and the subscription still matches by its key and keeps its filter. [INT-01]

The flow rejoins at step 6.

### A4 — Send actions as tickets (at step 5)

1. An owner chooses "Send as tickets" on a case. [INT-02]
2. The system makes one ticket per action through the ticket provider and stores the ticket reference on the action, and a second request makes no duplicate. [INT-02]
3. The system sets the action's status when its ticket closes at the provider. [INT-02]

The flow rejoins at step 7.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-18.1 Import a spreadsheet register | Basic | REP-S4 | Prepared |
| UC-18.2 Signed webhooks with a delivery log | Basic, A1 | INT-S1 | Prepared |
| UC-18.3 Each event is delivered once | Basic, A2 | INT-S2 | Prepared |
| UC-18.4 Subscriptions keep keys | Basic, A3 | INT-S5 | Prepared |
| UC-18.5 Actions as tickets | Basic, A4 | INT-S3 | Prepared |
| UC-18.6 The audit stream to SEB's SIEM | Basic | INT-S4 | Prepared |
