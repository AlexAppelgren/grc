# UC-20 — Send feedback and act on it

| | |
|---|---|
| Primary actor | Member |
| Supporting actors | Administrator, Mail relay |
| Goal | Tell the product team about an idea, an improvement or a fault, and hear what they decided |
| State | All Flows Fulfilled |
| Narrative level | Essential Outline |

## Basic flow

The use case starts when a member opens "Send feedback" from the account menu on any signed-in screen.

1. The system shows the dialog with the categories from the feedback category list. [FBK-01, FBK-04]
2. The member chooses a category and writes a title and a description. [FBK-01]
3. The member sends the feedback. [FBK-01]
4. The system adds the page's path without its query or fragment, the app version and the browser, stores the feedback with the status "new", and writes an audit row that holds none of the member's text. [FBK-01, FBK-04]
5. The member opens "My feedback" and sees what they sent with its status. [FBK-02]
6. An administrator who holds `feedback.manage` lists all feedback and filters it by status, category, and open or closed. [FBK-03]
7. The administrator sets a status and writes an answer. [FBK-03]
8. The system stores the change at the next version and tells the member that the team decided. [FBK-02, FBK-03]
9. The member reads the answer on their own feedback. [FBK-02]

The use case ends when the member has read the team's answer.

## Alternative flows

### A1 — Category or title refused (at step 3)

1. The system refuses a category that no row of the list holds, or a title of spaces only, and stores nothing. [FBK-01, FBK-04]
2. The member corrects the field. [FBK-01]

The flow rejoins at step 3.

### A2 — Too much feedback in an hour (at step 3)

1. The system refuses the feedback once the member has sent `FEEDBACK_PER_HOUR` in the last hour. [FBK-04]

The use case ends.

### A3 — Closed without an answer (at step 7)

1. The system refuses a closed status that has no answer, and the feedback stays as it was. [FBK-03]
2. The administrator writes an answer. [FBK-03]

The flow rejoins at step 7.

### A4 — Someone else changed it first (at step 8)

1. The system refuses a change that names an old version. [FBK-03]
2. The administrator reloads the feedback and decides again. [FBK-03]

The flow rejoins at step 7.

### A5 — Another member asks for it (at step 5)

1. A member without `feedback.manage` asks for someone else's feedback, and the system answers as if it did not exist. [FBK-02]

The use case ends.

## Slices

| Slice | Flows | Test cases | State |
|---|---|---|---|
| UC-20.1 Send feedback and hear the answer | Basic | FBK-S1, FBK-S2, FBK-S3 | Verified |
| UC-20.2 Feedback that is refused | Basic, A1, A2 | FBK-S4, FBK-S5 | Verified |
| UC-20.3 The team's answer is checked | Basic, A3, A4 | FBK-S3 | Verified |
| UC-20.4 Feedback stays the sender's | Basic, A5 | FBK-S2 | Verified |
