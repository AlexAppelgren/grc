using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Platform.Http;
using System.ComponentModel;

using ComplianceWatch.Modules.Register;

namespace ComplianceWatch.Modules.Collab;

[Description("A new comment on one record.")]
public sealed record CollabCommentInput(
    [property: Description("The kind of record: obligation, change_case, action, tenant_obligation or tenant_agent; at most 64 characters.")] string SubjectType,
    [property: Description("The record's id.")] Guid SubjectId,
    [property: Description("What you want to say, 1 character to COMMENT_MAX_CHARS (4000 by default).")] string Body,
    [property: Description("The members to mention, each told once if they can read the record; at most the members of the organisation.")] IReadOnlyList<Guid> MentionUserIds = null!);

[Description("The comment as written, with the mentioned people the notice did not reach.")]
public sealed record CollabCommentCreated(
    [property: Description("The comment's id.")] Guid Id,
    [property: Description("The kind of record, at most 64 characters.")] string SubjectType,
    [property: Description("The record's id.")] Guid SubjectId,
    [property: Description("What the author wrote.")] string? Body,
    [property: Description("The people the comment names.")] IReadOnlyList<NamedRef> Mentions,
    [property: Description("Who wrote it.")] NamedRef Author,
    [property: Description("When it was written.")] DateTime CreatedAt,
    [property: Description("When it was last edited, or null.")] DateTime? EditedAt,
    [property: Description("When it was deleted, or null.")] DateTime? DeletedAt,
    [property: Description("True while the author may still edit it.")] bool CanEdit,
    [property: Description("True for the author.")] bool CanDelete,
    [property: Description("Mentioned people who were not told, because they cannot read the record or switched mentions off; never the reason.")] IReadOnlyList<NamedRef> UndeliveredMentions);

[Description("The new text of a comment.")]
public sealed record CollabCommentPatch(
    [property: Description("The new text, 1 character to COMMENT_MAX_CHARS (4000 by default).")] string Body);

[Description("A comment the caller wrote or was mentioned in, with its record's title.")]
public sealed record CollabMyComment(
    [property: Description("The comment's id.")] Guid Id,
    [property: Description("The kind of record, at most 64 characters.")] string SubjectType,
    [property: Description("The record's id.")] Guid SubjectId,
    [property: Description("The record's own title in the reader's language.")] string SubjectTitle,
    [property: Description("For a case, the change whose page holds it; otherwise null.")] Guid? ChangeId,
    [property: Description("What the author wrote.")] string? Body,
    [property: Description("The people the comment names, by name.")] IReadOnlyList<NamedRef> Mentions,
    [property: Description("Who wrote it.")] NamedRef Author,
    [property: Description("When it was written.")] DateTime CreatedAt,
    [property: Description("When it was last edited, or null.")] DateTime? EditedAt,
    [property: Description("Always null: deleted comments are left out.")] DateTime? DeletedAt,
    [property: Description("True while the caller may still edit it.")] bool CanEdit,
    [property: Description("True when the caller wrote it.")] bool CanDelete);

[Description("One page of the caller's comments or mentions, newest first.")]
public sealed record CollabMyCommentPage(
    [property: Description("The comments on this page.")] IReadOnlyList<CollabMyComment> Items,
    [property: Description("How many there are on kinds the caller can read.")] int Total,
    [property: Description("Kinds of record with matching comments the caller's role cannot read; never the records themselves.")] IReadOnlyList<string> PermissionLimitedKinds);

[Description("One thing a person was told about.")]
public sealed record CollabNotification(
    [property: Description("The notification's id.")] Guid Id,
    [property: Description("What happened: assigned, mention, signoff_requested, approval_requested, due_soon, overdue, escalation, proposal_waiting, saved_search_hit, participant_added, involved_item_changed, review_due or feedback_triaged."), AllowedValues("assigned", "mention", "signoff_requested", "approval_requested", "due_soon", "overdue", "escalation", "proposal_waiting", "saved_search_hit", "participant_added", "involved_item_changed", "review_due", "feedback_triaged")] string Kind,
    [property: Description("The kind of record, at most 64 characters.")] string SubjectType,
    [property: Description("The record's id.")] Guid SubjectId,
    [property: Description("The record's own title in the person's language when they were told.")] string Title,
    [property: Description("When it was written.")] DateTime CreatedAt,
    [property: Description("When the person marked it read, or null.")] DateTime? ReadAt);

[Description("One page of the caller's notifications, newest first.")]
public sealed record CollabNotificationPage(
    [property: Description("The notifications on this page.")] IReadOnlyList<CollabNotification> Items,
    [property: Description("How many match in all.")] int Total);

[Description("A person or a team to name on a register entry or a case: exactly one of userId and teamKey.")]
public sealed record CollabParticipantInput(
    [property: Description("What they take part in: obligation (the register entry) or change (its case)."), AllowedValues("obligation", "change")] string SubjectType,
    [property: Description("The obligation's or the change's id.")] Guid SubjectId,
    [property: Description("The member to add, or null when a team is added.")] Guid? UserId = null,
    [property: Description("The key of the team to add, or null when a person is added.")] string? TeamKey = null);
