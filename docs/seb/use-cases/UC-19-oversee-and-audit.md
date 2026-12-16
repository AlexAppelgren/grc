# UC-19 — Oversee and audit

| | |
|---|---|
| Primary actor | Auditor |
| Supporting actors | Security administrator, Platform administrator, Member, Compliance officer, Schedule |
| Goal | Prove who did what and when, and see that the service is healthy |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when an auditor opens the audit log.

1. The system lists the audit events, the newest first, each written in the transaction of its change with the actor, the action, the record with its title at that time, a summary, and the values before and after. [AUD-01]
2. The auditor filters the events by kind of record, record, actor and time, and the kind filter offers only the kinds that this edition writes. [AUD-01]
3. The system shows the values before and after of an event, and shows that an Entra ID step-up confirmed it when the event names one. [AUD-01, ID-06]
4. The auditor opens the AI log and narrows it to one record. [AUD-02]
5. The system lists each model output with its purpose, model, version, input reference, output, citations, review state and feedback. [AUD-02]
6. A security administrator opens the security log. [ID-11]
7. The system lists the sign-ins, refused sign-ins, step-ups, ended sessions and machine identities registered and revoked, each with its method, person, outcome, address and time. [ID-11]
8. A platform administrator opens System health in the library console. [ADM-02]
9. The system shows the events that wait for the worker and since when, the events that the worker gave up, and each scheduled job with its last run and whether it works. [ADM-02]
10. The platform administrator hands an event that the worker gave up back to the worker. [ADM-02]
11. The system delivers the event again and writes an audit row that names the platform administrator. [ADM-02, AUD-01]

The use case ends when the auditor knows who did what and when, and the platform administrator knows that the background work keeps up.

## Alternative flows

### A1 — The audit trail cannot change (at step 1)

1. The system undoes a change when its audit row cannot be written in the same transaction. [AUD-01]
2. The database refuses each update or delete of an audit row from the app's role. [AUD-01]

The flow rejoins at step 1.

### A2 — An agent decided (at step 3)

1. The system shows an event that an agent wrote with the agent, its definition version and the machine identity it called as, and with no step-up. [AUD-01, AUD-02]
2. The auditor finds the model call behind the decision in the AI log, with its citations and review state. [AUD-02]

The flow rejoins at step 4.

### A3 — A member reports a problem with a library record (at step 4)

1. A member reports that a library record looks wrong. [AUD-03]
2. The system keeps the report inside SEB, and its text reaches no log, no outbox payload and no model. [AUD-03]
3. A compliance officer reads the reports and closes one when the watch agents' re-check has proposed the correction. [AUD-03]

The flow rejoins at step 4.

### A4 — Records past the retention period (at step 1)

1. The schedule starts the daily purge. [AUD-04]
2. The system deletes each record whole ten years after its last use, through one path that the database guards, and never updates a ledger row. [AUD-04]
3. The system refuses a cutoff younger than one year, and writes one audit row with counts only. [AUD-04]

The flow rejoins at step 1.

### A5 — A part of the service fails (at step 9)

1. The system names the part that fails, and shows a scheduled job that stopped working with the kind of its last error, never its message. [ADM-02]

The flow rejoins at step 10.

### A6 — A person without the console permission (at step 8)

1. The system offers each console screen only to the library team role that owns it, and gives no link to any other person. [ADM-02]
2. The system answers another person's request with 403 and the permission that is missing, and the screen names it. [ADM-02, ID-09]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-19.1 Read who did what, with before and after | Basic | AUD-S3, AUD-S10 | Verified |
| UC-19.2 Read the AI log | Basic | AUD-S4 | Verified |
| UC-19.3 Read the security log | Basic | ID-S22 | Verified |
| UC-19.4 Keep the background work going | Basic | ADM-S20, ADM-S21 | Verified |
| UC-19.5 The audit trail cannot change | Basic, A1 | AUD-S1, AUD-S2 | Implemented |
| UC-19.6 An agent's decision on the trail | Basic, A2 | AUD-S9 | Implemented |
| UC-19.7 A problem report stays inside SEB | Basic, A3 | AUD-S5 | Verified |
| UC-19.8 The retention purge | Basic, A4 | AUD-S6, AUD-S8 | Defined |
| UC-19.9 System health names what is wrong | Basic, A5 | ADM-S5 | Defined |
| UC-19.10 Each console screen for its own role | Basic, A6 | ADM-S4, ADM-S20 | Verified |
