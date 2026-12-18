# UC-09 — Read the obligations inventory

| | |
|---|---|
| Primary actor | Reader |
| Supporting actors | none |
| Goal | Know what each obligation says, which version holds on a date, and what changed |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a reader opens the inventory.

1. The system lists the regulations inside the regulatory scope, each with its obligations counted in the library and in the scope, and from the register those not yet decided and the open gaps. [INV-01, FP-03]
2. The reader narrows the list by country, regulation, duty type, term or text, and a filter only an obligation has keeps the regulations with an obligation it lets through. [FP-04, INV-01]
3. The reader opens a regulation's row, and the system lists its obligations under it, each with its instrument named in one to three words, its duty type and its scope terms. [INV-03, INV-01]
4. The reader opens an obligation. [INV-03]
5. The system shows the plain-language duty, the duty type, the scope facets, the trigger, the retention, the sanction exposure, the provenance and the related obligations, with the instrument, the regime and the binding level in the header. [INV-03]
6. The system shows the summary in the reader's language, labels a machine translation until a person confirms it, and shows the words of each cited provision in the language the authority published them in, the original marked. [INV-05, INV-02]
7. The system shows the source link and the last-verified date, or the label machine-confirmed when an agent confirmed the record. [INV-06]
8. The reader reads the obligation as of a date, and the system returns the version in force on that date. [INV-04]
9. The reader chooses "Show what changed", and the system marks the changed sentences between two versions and names their effective dates. [INV-04]
10. The reader opens the regulation of the obligation and sees its level, binding force, official reference, jurisdiction, authority, regime, in-force dates with their precision, lineage, summary, duty counts and provision tree. [INV-01, INV-02, INV-09]

The use case ends when the reader knows what the obligation says, which version holds on the date, and what changed.

## Alternative flows

### A1 — Outside the scope (at step 1)

1. The reader chooses "Show all items" in the scope filter. [FP-03]
2. The system adds the records outside the regulatory scope, each marked as outside it. [FP-03]

The flow rejoins at step 4.

### A2 — Markets we watch (at step 1)

1. The reader chooses "Markets we watch". [FP-04]
2. The system lists only the records that a watched market adds, each with the name of the market, while the other dimensions of the scope still apply. [FP-04, FP-01]

The flow rejoins at step 4.

### A3 — A standard (at step 10)

1. The system shows a standard as an instrument of the level "Standard" with its public facts, its catalogue link and its one conformance obligation. [INV-08, INV-01]
2. The system shows "Standard" in the binding slot and says that the text of the standard is licensed and not held. [INV-08, INV-02]

The use case ends.

### A4 — A directive (at step 10)

1. The system says that a directive binds the member states, and lists the national laws that implement it with the duties each holds and how many fall in the scope. [INV-09]
2. The reader opens a national law in place and reads its duties. [INV-09]

The use case ends.

### A5 — The organisation's own record (at step 4)

1. The reader opens a record of the organisation's own, which reads "Private to us" beside the shared library. [OWN-04, INV-07]
2. The system keeps the record from every agent access entry, whose answer says how many of the organisation's own records it left out. [OWN-04]

The flow rejoins at step 5.

### A6 — This looks wrong (at step 7)

1. The reader chooses "This looks wrong" and describes the problem. [INV-06]
2. The system creates a problem report inside SEB, and the reader sees it acknowledged. [INV-06, AUD-03]

The use case ends.

### A7 — Library updates (at step 1)

1. The reader opens "Library updates" and sees each change that an approved proposal made to the library. [PRO-03]

The flow rejoins at step 4.

### A8 — Group by nothing (at step 1)

1. The reader groups the inventory by "None". [INV-03]
2. The system lists the obligations themselves, each with its instrument named in one to three words, its duty type and its scope terms, and the address keeps the choice. [INV-03, INV-01]

The flow rejoins at step 4.

### A9 — Search the grouped inventory (at step 2)

1. The reader searches a phrase in the inventory grouped by regulation. [SRC-01, INV-01]
2. The system lists every regulation whose reference or name matches and every regulation with an obligation the hybrid search finds, inside the scope and every filter set, the regulation of the best match first, and says how many regulations it found. [SRC-01, SRC-02, FP-03]
3. The system opens each regulation found through its obligations in place to its matching obligations only, best first, and says how many of its obligations in view match, or at least how many when the search may have left some out; a regulation found only by its name stays closed and says so. [INV-03, SRC-01]
4. The reader follows the link under the matches to the regulation's page, whose own obligation search runs the same hybrid search for that regulation, starting with the phrase, the scope, the answer and the date. [INV-01, INV-03, SRC-01]
5. The reader goes back and finds the inventory with the same search. [INV-01]

The flow rejoins at step 4.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-09.1 Read an obligation, its version on a date and what changed | Basic | INV-S1, INV-S2, INV-S3, INV-S4, INV-S5, INV-S6, INV-S10, INV-S14, INV-S17, INV-S18, INV-S20, INV-S22, INV-S23 | Verified |
| UC-09.2 Look outside the scope | Basic, A1 | FP-S4 | Verified |
| UC-09.3 Markets we watch | Basic, A2 | FP-S13 | Verified |
| UC-09.4 A standard | Basic, A3 | INV-S11 | Verified |
| UC-09.5 A directive and its national laws | Basic, A4 | INV-S16, INV-S19, INV-S21 | Verified |
| UC-09.6 Our own records | Basic, A5 | INV-S9, INV-S15 | Verified |
| UC-09.7 Report a problem | Basic, A6 | INV-S7 | Verified |
| UC-09.8 Library updates | Basic, A7 | PRO-S7 | Verified |
| UC-09.9 Regulations and their obligations in one view | Basic, A8 | INV-S24 | Verified |
| UC-09.10 One search finds regulations and their obligations | Basic, A9 | INV-S25 | Verified |
