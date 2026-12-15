using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Me;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ComplianceWatch.Modules.Register;

namespace ComplianceWatch.Modules.Collab;

/// <summary>The unread notifications behind the bell, for /me (identity/me_logic.py counts.unreadNotifications).</summary>
public sealed class CollabMeCounter(AppDb db) : IMeCounter
{
    public async Task<IReadOnlyDictionary<string, int>> Count(Caller caller, CancellationToken ct) =>
        new Dictionary<string, int> { ["unreadNotifications"] = await db.Notifications.CountAsync(n => n.UserId == caller.UserId && n.ReadAt == null, ct) };
}

public sealed class CollabModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => CollabSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<Notifier>();
        services.AddScoped<MailDesk>();
        services.AddScoped<CommentsLogic>();
        services.AddScoped<InboxLogic>();
        services.AddScoped<ParticipantsLogic>();
        services.AddScoped<IMeCounter, CollabMeCounter>();
        services.AddScoped<IOutboxHandler, InvolvedItemChanged>();
        services.AddScoped<IOutboxHandler, FeedbackTriaged>();
        services.AddScoped<IOutboxHandler, CaseNotices>();
        services.AddScoped<IOutboxHandler, RiskAcceptanceRequested>();
        services.AddScoped<IOutboxHandler, AgentPaused>();
        services.AddScoped<ReminderJob>();
        services.AddScoped<DigestJob>();
        services.AddScoped<IScheduledJob>(sp => sp.GetRequiredService<ReminderJob>());
        services.AddScoped<IScheduledJob>(sp => sp.GetRequiredService<DigestJob>());
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        api.MapGet("/notifications", (bool? unread, int? limit, int? offset, InboxLogic logic, Settings settings, CancellationToken ct) =>
                logic.List(unread ?? false, Paging.Validate(settings, limit, offset), ct))
            .RequirePerson().WithTags("Collab")
            .WithName("listNotifications")
            .WithSummary("See what you have been told about")
            .WithDescription("The caller's own notifications, newest first; `unread=true` lists only those not yet read. A notification on a record the caller can no longer read keeps the title it was written with. Errors: `unauthenticated` (401).");

        api.MapPost("/notifications/read-all", async (InboxLogic logic, CancellationToken ct) =>
            {
                await logic.MarkAll(ct);
                return TypedResults.NoContent();
            })
            .RequirePerson().WithTags("Collab")
            .WithName("markAllNotificationsRead")
            .WithSummary("Mark every notification read")
            .WithDescription("Stamps every unread notification of the caller read and records one `notification.read` audit event with their ids. Errors: `unauthenticated` (401), `read_only_credential` (403).");

        api.MapPost("/notifications/{notification_id:guid}/read", async ([FromRoute(Name = "notification_id")] Guid notificationId, InboxLogic logic, CancellationToken ct) =>
            {
                await logic.MarkRead(notificationId, ct);
                return TypedResults.NoContent();
            })
            .RequirePerson().WithTags("Collab")
            .WithName("markNotificationRead")
            .WithSummary("Mark one notification read")
            .WithDescription("Once; again changes nothing. Errors: `not_found` (404) for another person's notification, never 403; `read_only_credential` (403).");

        api.MapGet("/comments", (string subjectType, Guid subjectId, int? limit, int? offset, CommentsLogic logic, Settings settings, CancellationToken ct) =>
                logic.List(subjectType, subjectId, Paging.Validate(settings, limit, offset), ct))
            .RequirePerson().WithTags("Collab")
            .WithName("listComments")
            .WithSummary("Read a record's comments")
            .WithDescription("A record's comments, oldest first, a deleted one without its text. The gate is in the logic: a person whose roles read the record's kind (library.read for an obligation, cases.read for a case or an action, register.read for a register entry, agents.manage for an agent). Errors: `unauthenticated` (401), `unsupported_subject` (422) for a kind that takes no comments, `not_found` (404) for a record that does not exist or the caller may not read.");

        api.MapPost("/comments", async (CollabCommentInput body, CommentsLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Add(body, ct)))
            .RequirePermission(Permissions.CommentsWrite).WithTags("Collab")
            .WithName("addComment")
            .WithSummary("Comment on a record")
            .WithDescription("Writes a comment on one record, optionally mentioning members, each told once if they can read the record. The audit event holds the comment's and the mentioned people's ids, never the text. Errors: `permission_denied` (403) without comments.write, `not_found` (404), `unsupported_subject` (422), `validation_error` (422) for an empty text, `comment_too_long` (422) above COMMENT_MAX_CHARS, `unknown_member` (422) for a mention that is not a member.");

        api.MapPatch("/comments/{comment_id:guid}", ([FromRoute(Name = "comment_id")] Guid commentId, CollabCommentPatch body, CommentsLogic logic, CancellationToken ct) =>
                logic.Edit(commentId, body, ct))
            .RequirePermission(Permissions.CommentsWrite).WithTags("Collab")
            .WithName("editComment")
            .WithSummary("Edit your comment")
            .WithDescription("The author's own comment, within COMMENT_EDIT_MINUTES of writing it; the replaced text is kept in an append-only revision. Errors: `not_found` (404), `not_author` (403), `edit_window_closed` (409), `validation_error` or `comment_too_long` (422).");

        api.MapDelete("/comments/{comment_id:guid}", async ([FromRoute(Name = "comment_id")] Guid commentId, CommentsLogic logic, CancellationToken ct) =>
            {
                await logic.Delete(commentId, ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(Permissions.CommentsWrite).WithTags("Collab")
            .WithName("deleteComment")
            .WithSummary("Delete your comment")
            .WithDescription("Marks the author's own comment deleted; it keeps its place without its text. A second delete changes nothing. Errors: `not_found` (404), `not_author` (403).");

        api.MapGet("/me/comments", ([AllowedValues("written", "mentioned")] string about, int? limit, int? offset, CommentsLogic logic, Settings settings, CancellationToken ct) =>
                logic.Mine(about, Paging.Validate(settings, limit, offset), ct))
            .RequirePerson().WithTags("Collab")
            .WithName("listMyComments")
            .WithSummary("List your comments or your mentions")
            .WithDescription("`about=written` lists the caller's comments, `about=mentioned` others' comments that name the caller, newest first, on kinds the caller can read; the other kinds are named in `permissionLimitedKinds`. Errors: `validation_error` (422) for another `about`.");

        api.MapGet("/participants", ([AllowedValues("obligation", "change")] string subjectType, Guid subjectId, int? limit, int? offset, ParticipantsLogic logic, Settings settings, CancellationToken ct) =>
                logic.List(subjectType, subjectId, Paging.Validate(settings, limit, offset), ct))
            .RequirePerson().WithTags("Collab")
            .WithName("listParticipants")
            .WithSummary("List who takes part in an obligation or a case")
            .WithDescription("The live participants of the register entry for an obligation, or of the case for a change, in the order they were added. The gate is in the logic: register.read for an obligation, cases.read for a change. Errors: `permission_denied` (403) naming the permission, `not_found` (404) for an obligation that does not exist or a change with no case.");

        api.MapPost("/participants", async (CollabParticipantInput body, ParticipantsLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Add(body, ct)))
            .RequirePerson().WithTags("Collab")
            .WithName("addParticipant")
            .WithSummary("Add a person or a team to an obligation or a case")
            .WithDescription("Names a person or a team on the register entry (created on the first add) or the case; it grants nothing. The gate is in the logic: register.edit for an obligation, cases.contribute for a change. Errors: `permission_denied` (403), `not_found` (404), `invalid_transition` (409) for a closed or dismissed case, `already_participant` (409), `validation_error` (422) for both or neither of userId and teamKey, `unknown_member`, `unknown_key`, `participant_cannot_read` and `too_many_participants` (422).");

        api.MapDelete("/participants/{participant_id:guid}", async ([FromRoute(Name = "participant_id")] Guid participantId, [AllowedValues("obligation", "change")] string subjectType, Guid subjectId,
                ParticipantsLogic logic, CancellationToken ct) =>
            {
                await logic.Remove(subjectType, subjectId, participantId, ct);
                return TypedResults.NoContent();
            })
            .RequirePerson().WithTags("Collab")
            .WithName("removeParticipant")
            .WithSummary("Remove a participant, or leave an obligation or a case")
            .WithDescription("Ends one participation, never deleting it: a person may always leave (`participant.left`); removing anyone else (`participant.removed`) needs register.edit on an obligation or cases.contribute on a case, and an obligation needs register.read. Errors: `permission_denied` (403) naming the permission, `not_found` (404) for a participation that is not live on this record.");
    }
}
