# UC-11 — Start the day

| | |
|---|---|
| Primary actor | Member |
| Supporting actors | Schedule, Mail relay, Entra ID |
| Goal | See what needs them today and what is coming |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a member opens Today.

1. The system shows the next dates as the same short list on a phone and on a desktop, and marks the lead change. [HOM-01, FP-03]
2. The system shows where the bank stands: the obligations that apply, each in its worst status, and the open gaps. [HOM-01]
3. The system shows what waits for the member's decision, counted from the member's own permissions and without the requests the member made. [HOM-01]
4. The system shows how many sources were checked and which failed. [HOM-01]
5. The member reads "This week in brief" and opens the full briefing, filtered by the regulatory scope. [HOM-02, FP-03]
6. The member opens My work and sees what they and their teams own or take part in, as overdue, due soon, changes on their items and the rest, each item once. [HOM-05, TEN-03, COL-04]
7. The member opens the roadmap and sees the quarters ahead with the regulatory dates inside the regulatory scope and the bank's own deadlines with their owners. [HOM-03, FP-03]
8. The member expands a card in place and reads the change summary and the next step. [HOM-03]

The use case ends when the member knows what needs them today and what is coming.

## Alternative flows

### A1 — A panel the member may not read (at step 1)

1. The system shows Today without the panels the member may not read, such as the lead change, the source panel or where the bank stands, and does not refuse the page. [HOM-01]

The flow rejoins at step 5.

### A2 — The briefing is mailed (at step 5)

1. The Schedule starts the weekly mail job. [HOM-02]
2. The system stores a snapshot of the briefing with its date and the regulatory scope of that time, and the mail relay sends a link to the snapshot. [HOM-02]
3. The member opens the snapshot, which a later change to the feed does not alter. [HOM-02]

The flow rejoins at step 6.

### A3 — Items the member may not read, or items outside the scope (at step 6)

1. The system lists the member's own items also when the regulatory scope leaves them out. [HOM-05]
2. The system returns no row and no count of a record the member may not read, and says that permissions limit the list. [HOM-05]

The flow rejoins at step 7.

### A4 — A department's view (at step 6)

1. A member opens the view of a department, and the system lists the work of its teams and of the units below it, and names the team or the person responsible. [HOM-05, TEN-02, TEN-03]
2. The system grants nothing through the view and leaves out a member who is deactivated. [HOM-05]

The flow rejoins at step 7.

### A5 — Bring a colleague in (at step 6)

1. The member opens an item from My work and adds a colleague as a participant. [COL-04]
2. The system lists the item in the colleague's My work with the reason "You take part", and in the department's view with the member named as responsible. [HOM-05, COL-04]
3. The colleague leaves the item, and the system removes it from their My work and writes both events to the audit trail. [COL-04, AUD-01]

The flow rejoins at step 7.

### A6 — Subscribe to the calendar (at step 7)

1. The member makes a calendar feed with a fresh Entra ID step-up and copies its token address. [HOM-04]
2. The system serves the regulatory dates of the roadmap at that address as an ICS file, and never the bank's own deadlines. [HOM-04, HOM-03]
3. The member revokes the feed, and the address answers 404. [HOM-04]

The flow rejoins at step 8.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-11.1 Today at a glance | Basic | HOM-S1, HOM-S2 | Verified |
| UC-11.2 The weekly briefing and its snapshot | Basic, A2 | HOM-S3 | Verified |
| UC-11.3 My work lists my items | Basic | HOM-S7 | Verified |
| UC-11.4 Every kind of work reaches My work | Basic | HOM-S8, HOM-S11, HOM-S14 | Implemented |
| UC-11.5 The roadmap with our own deadlines | Basic | HOM-S4, HOM-S6, HOM-S15 | Verified |
| UC-11.6 Panels and rows the member may not read | Basic, A1, A3 | HOM-S1, HOM-S10 | Verified |
| UC-11.7 A department's view | Basic, A4 | HOM-S9 | Implemented |
| UC-11.8 Monday morning | Basic, A5 | HOM-S13 | Verified |
| UC-11.9 The calendar feed | Basic, A6 | HOM-S5, HOM-S15 | Verified |

UC-11.7 stays Implemented although its test cases pass: only the Django test proves that a deactivated member drops out of the department's view.
