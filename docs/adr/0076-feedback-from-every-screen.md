# ADR 0076 — Feedback from every screen, triaged in the app

**Date:** 2026-12-15 · **Status:** accepted (Alex, in chat, 2026-12-15: "The user should have a feedback button in the UI where they can help request new features/improvemtns ideas or report something that looks like a bug"; D-156, FBK-01 to FBK-04, `docs/seb/SPEC.md` section 9)

## Context

People who use the app have no way to tell the product team what they want or what looks
wrong. Problem reports (AUD-03) are about a library record, not about the app.

## Decision

1. "Send feedback" in the account menu of every signed-in screen opens a dialog: category,
   title, description. The app adds the path (no query or fragment), the app version and the
   browser. No screenshots, because a screenshot can carry any record on screen.
2. Feedback is a table of its own with a running number. Category and status are
   vocabularies (`feedback_category`, `feedback_status`), so an admin extends them.
3. `feedback.create` is in every system role and in both library team roles;
   `feedback.manage` is in admin. The sender
   reads their own; a manager reads all, sets the status and answers. A closed status needs
   an answer; `If-Match` refuses a stale change. The sender is notified through the outbox
   topic `feedback.triaged`.
4. Feedback text is SEB's content: never in a log, analytics or a model. The audit row names
   the feedback, its category and its status, never what the person wrote. `FEEDBACK_PER_HOUR` limits sending.

## Consequences

- The product team triages inside the app; an export to a ticket system can come later
  through the integrations outbox.
