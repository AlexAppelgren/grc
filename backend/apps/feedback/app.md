# feedback — Feedback

> **App spec.** Source: `docs/seb/SPEC.md` section 9 and `PRD.md` group FBK (FBK-01–FBK-04,
> AC-FBK1–AC-FBK3). The group exists in the SEB edition only.
> The PRD is the source of truth, and `docs/seb/SPEC.md` amends it for the SEB edition; on
> any conflict they win. Update this file whenever the PRD version bumps or a feature lands.

## 1. Business / user context

The people who use Compliance Watch tell the product team what they want and what looks
wrong, without leaving the screen they are on. The account menu on every signed-in screen
has "Send feedback". It opens a dialog with a category, a title and a description. The app
adds the path of the page, the app version and the browser, and nothing else.

A person follows what they sent on "My feedback": its status and the team's answer. People
holding `feedback.manage` see everyone's feedback, set its status and answer it. A closed
status needs an answer, so nobody's idea is closed without a reason.

Feedback text is SEB's content. It never reaches a log, analytics or a model, and the audit
row holds the category and the status, never what the person wrote.

Feedback is not built in Django and will not be. This folder holds the spec and the skipped
stubs the Django requirements gate asks for, and no Django app. The code is the .NET module
`backend-dotnet/src/ComplianceWatch.Api/Modules/Feedback/Feedback.cs`; its tests are in
`backend-dotnet/tests/ComplianceWatch.Tests/FeedbackTests.cs` and carry the scenario IDs
below. The notification to the sender is the collaboration module's (COL-02).

Deliberately simple: no screenshots, no attachments, no comments under a piece of feedback,
no votes, and feedback is never deleted.

## 2. Requirements

Priority: MoSCoW (PRD §6). Status: `pending` | `in_progress` | `built` | `verified`.
Status describes the Django build, where feedback is not built. The column "SEB edition"
says what holds for the SEB edition; the .NET backend builds all four.

| ID | Requirement (condensed; full text in PRD) | Priority | Release | Status | SEB edition |
|----|----|----|----|----|----|
| FBK-01 | The account menu on every signed-in screen opens a dialog to send an idea, an improvement or something that looks wrong: a category, a title of 1 to 200 characters and a description of 1 to 5000. The app adds the page's path without query or fragment, the app version and the browser. No screenshots | M | SEB 1 | pending | new (SPEC 9) |
| FBK-02 | A person sees what they sent, its status and the team's answer on "My feedback", and is notified when the team decides on it | M | SEB 1 | pending | new (SPEC 9) |
| FBK-03 | A person holding `feedback.manage` lists all feedback, filters it by status, category and open or closed, and sets the status and an answer. A closed status needs an answer. A change that names an old version is refused | M | SEB 1 | pending | new (SPEC 9) |
| FBK-04 | Categories and statuses are vocabularies an admin extends. Feedback text never reaches a log, analytics or a model, and the audit row holds none of it. A person sends at most `FEEDBACK_PER_HOUR` (default 20) in an hour | M | SEB 1 | pending | new (SPEC 9) |

## 3. Acceptance criteria (from PRD, condensed)

- **AC-FBK1** Sending stores the feedback with status `new`, writes one audit row without
  the person's text, and answers 201 with the record.
- **AC-FBK2** A person reads their own feedback. Another person without `feedback.manage`
  gets 404 for it.
- **AC-FBK3** A change with an old version gets 409 `stale_write`. Closing without an
  answer gets 422. The sender gets a notification after the team decides.
- **Defaults, all read from settings or vocabulary rows:** `FEEDBACK_PER_HOUR` 20, between 1
  and 1000. Categories `idea`, `improvement`, `bug`. Statuses `new`, `under_review` and
  `planned` of kind `open`, `done` and `declined` of kind `closed`; `new` is the default.
  The page path is kept to 500 characters, the app version to 64 and the browser to 400.

## 4. Test scenarios (Gherkin)

Integration scenarios live in
`backend-dotnet/tests/ComplianceWatch.Tests/FeedbackTests.cs`, because feedback is not built
in Django; `tests_scenarios.py` here holds one skipped stub for each. E2E scenarios live in
`frontend/tests/e2e/seb-feedback.journey.spec.ts`. Each test carries its scenario ID.
Never delete a scenario without updating this file.

### FBK-S1 — Anyone sends feedback and the audit row holds no text they wrote `@integration` `@e2e` (FBK-01, FBK-04, AC-FBK1)
```gherkin
Given a signed-in reader on the page "/roadmap?q=secret#x"
When they send feedback with the category "bug", a title and a description
Then the answer is 201 with the record, its category "bug" and its status "new" of kind "open"
And the record's page path is "/roadmap", without the query and the fragment
And one audit row "feedback.created" names the reader as actor and the feedback as subject
And that row holds the category and the status, and no word of the title
And an outbox row carries that audit row
```

### FBK-S2 — The sender sees their own and nobody else's `@integration` `@e2e` (FBK-02, AC-FBK2)
```gherkin
Given feedback that Alice, a reader, sent
When Alice opens "My feedback"
Then her feedback is in the list with its status
When Bob, another reader without feedback.manage, asks for it by its id
Then the answer is 404
When Bob asks for the list of all feedback
Then the answer is 403 and names feedback.manage as the permission he lacks
```

### FBK-S3 — The product team answers and a stale version is refused `@integration` `@e2e` (FBK-03, AC-FBK3)
```gherkin
Given feedback at version 1 and an administrator holding feedback.manage
When the administrator sets the closed status "declined" with no answer
Then the answer is 422 and the feedback is unchanged
When they set the status "planned" with the answer "In the next release.", naming version 1
Then the feedback reads "planned" at version 2
When a second change still names version 1
Then the answer is 409 "stale_write"
And the sender reads the answer on their own feedback
And an outbox event "feedback.triaged" names the sender, which is what notifies them
```

### FBK-S4 — An unknown category and an empty title are refused and store nothing `@integration` (FBK-01, FBK-04)
```gherkin
Given a signed-in reader
When they send feedback with the category "complaint", which no row of the list holds
Then the answer is 422
When they send feedback whose title is spaces only
Then the answer is 422
And no feedback of theirs is stored
```

### FBK-S5 — A person sends at most FEEDBACK_PER_HOUR in an hour `@integration` (FBK-04)
```gherkin
Given FEEDBACK_PER_HOUR is 5
When a reader sends five pieces of feedback within the hour
Then each answers 201
When they send a sixth
Then the answer is 429 "rate_limited"
```
