# UC-10 — Search and ask

| | |
|---|---|
| Primary actor | Member |
| Supporting actors | Gemini |
| Goal | Find the right record and get a cited answer to a question |
| State | Sufficient Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a member types words or an identifier into search.

1. The member chooses filters from the lists, a view of the regulatory scope and an "as of" date, or keeps the defaults. [SRC-02, FP-03]
2. The system finds the words by keyword in each language's text search configuration and by concept through Gemini's embedding, and fuses the two rankings in one query. [SRC-01]
3. The system searches the chunks of the shared library only, so no text of SEB's own records is indexed or sent to a model. [SRC-01, OWN-04]
4. The system keeps the chunks that are valid on the "as of" date, carry the chosen keys and lie inside the chosen scope, and shows the match kind on each hit. [SRC-02, FP-03]
5. The member asks a question in Ask. [SRC-03]
6. The system finds the library chunks for the question and sends Gemini the question and those chunks only. [SRC-03]
7. The system streams an answer in which each statement cites a chunk, marks a cited obligation that has a pending change, and logs the model call with its purpose, model, version and citations. [SRC-03, AUD-02]
8. The member opens a citation and reads the cited obligation. [SRC-03]
9. The member marks the answer helpful or wrong. [AUD-02]

The use case ends when the member has the right record or a cited answer.

## Alternative flows

### A1 — The embedder is down or slow (at step 2)

1. The system finds the words by keyword only and still answers within the search's time limit. [SRC-01]

The flow rejoins at step 3.

### A2 — A filter key that no list holds (at step 1)

1. The system refuses a filter key that no active row of its list holds, and searches nothing. [SRC-02]
2. The member chooses another value. [SRC-02]

The flow rejoins at step 1.

### A3 — The inventory has no answer (at step 7)

1. The system answers "no answer" and states nothing, also for a question about what a standard's control requires. [SRC-03, INV-08]
2. The system offers a plain search. [SRC-03]

The flow rejoins at step 1.

### A4 — AI is off (at step 5)

1. The system refuses the question with "feature_off", makes no model call, and search finds by keyword only. [SRC-03, AGT-04]

The use case ends.

### A5 — Save the search (at step 4)

1. The member saves the search with notifications on. [SRC-04]
2. The system tells the member in their language when a new record that matches the search enters the library. [SRC-04]
3. The member opens the saved search and sees the new hit marked "New since your last visit". [SRC-04]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-10.1 Find a record by identifier and by concept | Basic, A1 | SRC-S1 | Implemented |
| UC-10.2 Each language is searched in its own way, and the library only | Basic | SRC-S2, SRC-S11 | Verified |
| UC-10.3 Filters and "as of" choose the records | Basic, A2 | SRC-S3 | Verified |
| UC-10.4 Search keeps inside the regulatory scope | Basic | SRC-S14 | Implemented |
| UC-10.5 A cited answer | Basic | SRC-S4, SRC-S10 | Verified |
| UC-10.6 No answer instead of a guess | Basic, A3 | SRC-S5 | Verified |
| UC-10.7 No answer about a standard's control | Basic, A3 | SRC-S12 | Implemented |
| UC-10.8 Only the question goes to a model, and AI can be off | Basic, A4 | SRC-S6 | Verified |
| UC-10.9 SEB's text under a standard stays out of the index | Basic | SRC-S13 | Implemented |
| UC-10.10 Saved searches tell what is new | Basic, A5 | SRC-S7 | Prepared |

UC-10.1 stays Implemented although its test cases pass: the scenario reranks the top 50 results, and this edition has no reranker yet (SPEC section 15).
