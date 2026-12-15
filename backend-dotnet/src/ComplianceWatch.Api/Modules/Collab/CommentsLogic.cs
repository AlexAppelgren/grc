using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

using ComplianceWatch.Modules.Register;

namespace ComplianceWatch.Modules.Collab;

/// <summary>
/// Comments on one record (COL-01) with the mentions that notify (COL-02), and the caller's
/// inbox. The text is the organisation's content: audit rows, log lines and notifications
/// carry the record's title and ids, never the body.
/// </summary>
public sealed class CommentsLogic(AppDb db, Caller caller, Auditor auditor, Notifier notifier, CollabSettings settings,
    TimeProvider clock, ILogger<CommentsLogic> log)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>The registry row and the record's title when the caller's roles read its kind and the record exists; otherwise the one 404.</summary>
    private async Task<(Subject Subject, string Title)> Readable(string subjectType, Guid subjectId, CancellationToken ct)
    {
        var subject = Subjects.Of(subjectType, forComments: true);
        var title = caller.Has(subject.ReadPermission)
            ? await Subjects.Title(db, subject, subjectId, await Org.LanguageOrder(db, caller.UserId, ct), ct)
            : null;
        return (subject, title ?? throw Problems.NotFound());
    }

    private string Checked(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) throw Problems.Invalid("body", "blank", "Write something before sending.");
        if (body.Length > settings.CommentMaxChars)
            throw Problems.Of("comment_too_long", $"A comment can be at most {settings.CommentMaxChars} characters.");
        return body;
    }

    private bool CanEdit(Comment c, DateTime now) =>
        c.AuthorId == caller.UserId && c.DeletedAt is null && now <= c.CreatedAt.AddMinutes(settings.CommentEditMinutes);

    private async Task<List<CollabComment>> Views(List<Comment> comments, CancellationToken ct)
    {
        var ids = comments.Select(c => c.Id).ToArray();
        var mentions = (await db.CommentMentions.Where(m => ids.Contains(m.CommentId))
                .Select(m => new { m.CommentId, Person = new NamedRef(m.UserId, m.User.Name) }).ToListAsync(ct))
            .ToLookup(m => m.CommentId, m => m.Person);
        var authors = await Names(comments.Select(c => c.AuthorId), ct);
        var now = Now;
        return comments.Select(c => new CollabComment(c.Id, c.SubjectType, c.SubjectId, Body: c.DeletedAt is null ? c.Body : null,
            Mentions: mentions[c.Id].ToList(), Author: new NamedRef(c.AuthorId, authors[c.AuthorId]), CreatedAt: c.CreatedAt, EditedAt: c.EditedAt,
            DeletedAt: c.DeletedAt, CanEdit: CanEdit(c, now), CanDelete: c.AuthorId == caller.UserId && c.DeletedAt is null)).ToList();
    }

    private async Task<Dictionary<Guid, string>> Names(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToArray();
        return await db.AppUsers.Where(u => wanted.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
    }

    public async Task<CollabCommentPage> List(string subjectType, Guid subjectId, (int Limit, int Offset) page, CancellationToken ct)
    {
        await Readable(subjectType, subjectId, ct);
        var rows = db.Comments.Where(c => c.SubjectType == subjectType && c.SubjectId == subjectId);
        var items = await rows.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        return new CollabCommentPage(await Views(items, ct), await rows.CountAsync(ct));
    }

    public async Task<CollabCommentCreated> Add(CollabCommentInput body, CancellationToken ct)
    {
        var (_, title) = await Readable(body.SubjectType, body.SubjectId, ct);
        var text = Checked(body.Body);
        var userId = caller.RequireUserId();
        var mentioned = (body.MentionUserIds ?? []).Distinct().ToList();
        var people = await db.Memberships.Where(m => mentioned.Contains(m.UserId) && m.DeactivatedAt == null).Select(m => new { m.UserId, m.User.Name })
            .ToDictionaryAsync(m => m.UserId, m => m.Name, ct);
        if (people.Count != mentioned.Count) throw Problems.Of("unknown_member", "Mention only people in your organisation.");
        var comment = new Comment
        {
            Id = Guid.CreateVersion7(), SubjectType = body.SubjectType, SubjectId = body.SubjectId, AuthorId = userId, Body = text, CreatedAt = Now,
        };
        db.Comments.Add(comment);
        db.CommentMentions.AddRange(mentioned.Select(p => new CommentMention { Id = Guid.CreateVersion7(), CommentId = comment.Id, UserId = p }));
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("comment.added", body.SubjectType, body.SubjectId, title, $"{caller.Label} commented on {title}",
            After: new { commentId = comment.Id, mentionUserIds = mentioned }), ct);
        var others = mentioned.Where(p => p != userId).ToList();
        var told = (await notifier.Notify(NotificationKinds.Mention, body.SubjectType, body.SubjectId, others.Select(p => (p, "mention")), null, ct))
            .Select(n => n.UserId).ToHashSet();
        log.LogInformation("comment {CommentId} added by {UserId}", comment.Id, userId);
        var view = (await Views([comment], ct))[0];
        return new CollabCommentCreated(view.Id, view.SubjectType, view.SubjectId, view.Body, view.Mentions, view.Author, view.CreatedAt,
            view.EditedAt, view.DeletedAt, view.CanEdit, view.CanDelete,
            others.Where(p => !told.Contains(p)).Select(p => new NamedRef(p, people[p])).ToList());
    }

    /// <summary>The caller's own comment, locked, with its record's title: absent or unreadable is 404, someone else's 403 not_author.</summary>
    private async Task<(Comment Comment, string Title)> Own(Guid commentId, CancellationToken ct)
    {
        var comment = await db.Comments.FromSql($"SELECT * FROM comment WHERE id = {commentId} FOR UPDATE").AsTracking()
            .SingleOrDefaultAsync(ct) ?? throw Problems.NotFound();
        var (_, title) = await Readable(comment.SubjectType, comment.SubjectId, ct);
        if (comment.AuthorId != caller.UserId)
            throw new ProblemException(403, "not_author", "Only the person who wrote a comment can change it.");
        return (comment, title);
    }

    public async Task<CollabComment> Edit(Guid commentId, CollabCommentPatch body, CancellationToken ct)
    {
        var (comment, title) = await Own(commentId, ct);
        if (!CanEdit(comment, Now))
            throw new ProblemException(409, "edit_window_closed", "This comment can no longer be edited. You can still delete it.");
        var text = Checked(body.Body);
        var revision = new CommentRevision { Id = Guid.CreateVersion7(), CommentId = comment.Id, Body = comment.Body, EditedById = caller.RequireUserId(), CreatedAt = Now };
        db.CommentRevisions.Add(revision);
        comment.Body = text;
        comment.EditedAt = Now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("comment.edited", comment.SubjectType, comment.SubjectId, title, $"{caller.Label} edited a comment on {title}",
            After: new { commentId = comment.Id, revisionId = revision.Id }), ct);
        log.LogInformation("comment {CommentId} edited by {UserId}", comment.Id, caller.UserId);
        return (await Views([comment], ct))[0];
    }

    public async Task Delete(Guid commentId, CancellationToken ct)
    {
        var (comment, title) = await Own(commentId, ct);
        if (comment.DeletedAt is not null) return;
        comment.DeletedAt = Now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("comment.deleted", comment.SubjectType, comment.SubjectId, title, $"{caller.Label} deleted a comment on {title}",
            After: new { commentId = comment.Id }), ct);
        log.LogInformation("comment {CommentId} deleted by {UserId}", comment.Id, caller.UserId);
    }

    /// <summary>GET /me/comments: the caller's comments, or others' that mention them, newest first, on kinds the caller can read.</summary>
    public async Task<CollabMyCommentPage> Mine(string about, (int Limit, int Offset) page, CancellationToken ct)
    {
        if (about is not ("written" or "mentioned")) throw Problems.Invalid("about", "enum", "about must be written or mentioned.");
        var userId = caller.RequireUserId();
        var commentKinds = Subjects.All.Where(s => s.Value.TakesComments).Select(s => s.Key).ToArray();
        var readable = Subjects.All.Where(s => s.Value.TakesComments && caller.Has(s.Value.ReadPermission)).Select(s => s.Key).ToArray();
        var matching = about == "written"
            ? db.Comments.Where(c => c.AuthorId == userId)
            : db.Comments.Where(c => c.CommentMentions.Any(m => m.UserId == userId) && c.AuthorId != userId);
        matching = matching.Where(c => c.DeletedAt == null && commentKinds.Contains(c.SubjectType));
        var limited = await matching.Where(c => !readable.Contains(c.SubjectType)).Select(c => c.SubjectType).Distinct().OrderBy(k => k).ToListAsync(ct);
        var visible = matching.Where(c => readable.Contains(c.SubjectType));
        var rows = await visible.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        var ids = rows.Select(c => c.Id).ToArray();
        var mentions = (await db.CommentMentions.Where(m => ids.Contains(m.CommentId)).OrderBy(m => m.User.Name).ThenBy(m => m.UserId)
            .Select(m => new { m.CommentId, Person = new NamedRef(m.UserId, m.User.Name) }).ToListAsync(ct)).ToLookup(m => m.CommentId, m => m.Person);
        var authors = await Names(rows.Select(c => c.AuthorId), ct);
        var order = await Org.LanguageOrder(db, userId, ct);
        var editUntil = Now.AddMinutes(-settings.CommentEditMinutes);
        var items = new List<CollabMyComment>();
        foreach (var c in rows)
        {
            var title = await Subjects.Title(db, Subjects.All[c.SubjectType], c.SubjectId, order, ct);
            if (title is null) continue;
            // A case's page is its change's page, so the row carries the change for the link.
            var changeId = c.SubjectType == "change_case"
                ? await db.ChangeCases.Where(cc => cc.Id == c.SubjectId).Select(cc => (Guid?)cc.ChangeId).FirstOrDefaultAsync(ct)
                : null;
            items.Add(new CollabMyComment(c.Id, c.SubjectType, c.SubjectId, title, changeId, c.Body, mentions[c.Id].ToList(),
                new NamedRef(c.AuthorId, authors[c.AuthorId]), c.CreatedAt, c.EditedAt, c.DeletedAt,
                c.AuthorId == userId && c.CreatedAt > editUntil, c.AuthorId == userId));
        }
        return new CollabMyCommentPage(items, await visible.CountAsync(ct), limited);
    }
}

/// <summary>A person's notification inbox (COL-02): their own rows, newest first, and marking them read.</summary>
public sealed class InboxLogic(AppDb db, Caller caller, Auditor auditor, TimeProvider clock, ILogger<InboxLogic> log)
{
    private IQueryable<Notification> Own() => db.Notifications.Where(n => n.UserId == caller.UserId);

    public async Task<CollabNotificationPage> List(bool unread, (int, int) page, CancellationToken ct)
    {
        var rows = Own();
        if (unread) rows = rows.Where(n => n.ReadAt == null);
        var found = await rows.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Select(n => new CollabNotification(n.Id, n.Kind, n.SubjectType, n.SubjectId, n.Title, n.CreatedAt, n.ReadAt)).ToPage(page, ct);
        return new CollabNotificationPage(found.Items, found.Total);
    }

    public async Task MarkRead(Guid id, CancellationToken ct)
    {
        Refuse.ReadOnly(caller);
        var row = await Own().FirstOrDefaultAsync(n => n.Id == id, ct) ?? throw Problems.NotFound();
        if (row.ReadAt is null) await Mark([row.Id], ct);
    }

    public async Task MarkAll(CancellationToken ct)
    {
        Refuse.ReadOnly(caller);
        var ids = await Own().Where(n => n.ReadAt == null).Select(n => n.Id).ToListAsync(ct);
        if (ids.Count > 0) await Mark(ids, ct);
    }

    private async Task Mark(List<Guid> ids, CancellationToken ct)
    {
        var readAt = clock.GetUtcNow().UtcDateTime;
        var marked = await Own().Where(n => ids.Contains(n.Id) && n.ReadAt == null).ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, readAt), ct);
        if (marked == 0) return;
        var one = ids.Count == 1;
        await auditor.Record(new AuditEntry("notification.read", "notification", one ? ids[0] : null,
            one ? "1 notification" : $"{ids.Count} notifications",
            $"{caller.Label} marked {(one ? "a notification" : $"{ids.Count} notifications")} read",
            After: new { notificationIds = ids, readAt }), ct);
        log.LogInformation("notifications read by {UserId}: {Count}", caller.UserId, ids.Count);
    }
}
