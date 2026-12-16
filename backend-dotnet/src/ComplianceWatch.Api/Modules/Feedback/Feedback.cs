using System.ComponentModel;
using ComplianceWatch.Data;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Entity = ComplianceWatch.Data.Entities.Feedback;

namespace ComplianceWatch.Modules.Feedback;

// FBK-01 to FBK-04 (docs/seb/SPEC.md section 9): the people who use the app send an idea, an
// improvement or something that looks wrong from any screen; they follow what happens to it;
// the product team triages it. Category and status are vocabularies (VOC-01): the API returns
// keys and kinds, and the screens take the labels from GET /vocab/feedback_category and
// /vocab/feedback_status. Feedback text is the bank's content: it never reaches a log,
// analytics or a model.

[Description("Something a person sent: what kind, what they wrote, where they were, and the product team's answer.")]
public sealed record FeedbackOut(
    [property: Description("The feedback's id.")] Guid Id,
    [property: Description("A short running number to quote in conversation, for example 42.")] int Number,
    [property: Description("The category's key: idea, improvement or bug, or a key an admin added.")] string CategoryKey,
    [property: Description("The status's key, for example new, under_review, planned, done or declined.")] string StatusKey,
    [property: Description("The status's kind: open while the team works on it, closed once it is decided.")] string StatusKind,
    [property: Description("The title the sender gave, at most 200 characters.")] string Title,
    [property: Description("What the sender wrote, at most 5000 characters.")] string Description,
    [property: Description("The app page the sender was on, without query or fragment, or empty.")] string PagePath,
    [property: Description("The app version the sender's browser ran.")] string AppVersion,
    [property: Description("Who sent it.")] NamedRef CreatedBy,
    [property: Description("When it was sent.")] DateTime CreatedAt,
    [property: Description("The product team's answer to the sender, or empty.")] string Response,
    [property: Description("Who answered, or null.")] NamedRef? RespondedBy,
    [property: Description("When the answer was last changed, or null.")] DateTime? RespondedAt,
    [property: Description("The record's version: send it in If-Match to change the status.")] int Version);

[Description("A new piece of feedback.")]
public sealed record FeedbackCreate(
    [property: Description("The category's key: idea, improvement or bug, or another active key of the feedback_category list.")] string CategoryKey,
    [property: Description("A short title, 1 to 200 characters.")] string Title,
    [property: Description("What you want to tell the team, 1 to 5000 characters.")] string Description,
    [property: Description("The page you were on. Only the path is kept; a query or fragment is dropped.")] string? PagePath = null,
    [property: Description("The app version your browser ran, at most 64 characters.")] string? AppVersion = null);

[Description("The product team's decision on a piece of feedback.")]
public sealed record FeedbackTriage(
    [property: Description("The new status's key, an active key of the feedback_status list.")] string StatusKey,
    [property: Description("The answer the sender sees, at most 5000 characters. Required when the status's kind is closed.")] string? Response = null);

public sealed class FeedbackLogic(AppDb db, Caller caller, Auditor auditor, Settings settings, TimeProvider clock, IHttpContextAccessor http)
{
    public async Task<FeedbackOut> Create(FeedbackCreate body, CancellationToken ct)
    {
        var title = body.Title.Trim();
        var description = body.Description.Trim();
        if (title.Length is 0 or > 200) throw Problems.Invalid("title", "length", "Give a title of 1 to 200 characters.");
        if (description.Length is 0 or > 5000) throw Problems.Invalid("description", "length", "Write 1 to 5000 characters.");
        var category = await db.FeedbackCategories.FirstOrDefaultAsync(c => c.Key == body.CategoryKey && c.Active, ct)
                       ?? throw Problems.Invalid("categoryKey", "unknown_key", "Choose one of the feedback categories.");
        var userId = caller.RequireUserId();
        var now = clock.GetUtcNow().UtcDateTime;
        var sentLastHour = await db.Feedbacks.CountAsync(f => f.CreatedById == userId && f.CreatedAt > now.AddHours(-1), ct);
        if (sentLastHour >= settings.FeedbackPerHour)
            throw Problems.Of("rate_limited", "You have sent a lot of feedback in the last hour. Try again later.");
        var status = await db.FeedbackStatuses.Where(s => s.Active && s.IsDefault).OrderBy(s => s.SortOrder).FirstAsync(ct);
        var row = new Entity
        {
            Id = Guid.CreateVersion7(),
            CategoryId = category.Id,
            StatusId = status.Id,
            Title = title,
            Description = description,
            PagePath = CleanPath(body.PagePath),
            AppVersion = Limit(body.AppVersion ?? "", 64),
            UserAgent = Limit(http.HttpContext?.Request.Headers.UserAgent.ToString() ?? "", 400),
            CreatedById = userId,
            CreatedAt = now,
            Response = "",
            Version = 1,
        };
        db.Feedbacks.Add(row);
        await db.SaveChangesAsync(ct);
        // The audit row names the feedback and its category, never what the person wrote.
        await auditor.Record(new AuditEntry("feedback.created", "feedback", row.Id, $"Feedback {category.Key}",
            "Sent feedback", After: new { category = category.Key, status = status.Key }), ct);
        return await Read(row.Id, ct);
    }

    public async Task<Page<FeedbackOut>> Mine((int, int) page, CancellationToken ct)
    {
        var userId = caller.RequireUserId();
        return await Project(db.Feedbacks.Where(f => f.CreatedById == userId)).ToPage(page, ct);
    }

    public Task<Page<FeedbackOut>> List(string? statusKey, string? categoryKey, string? statusKind, (int, int) page, CancellationToken ct)
    {
        var query = db.Feedbacks.AsQueryable();
        if (statusKey is not null) query = query.Where(f => f.Status.Key == statusKey);
        if (categoryKey is not null) query = query.Where(f => f.Category.Key == categoryKey);
        if (statusKind is not null) query = query.Where(f => f.Status.Kind == statusKind);
        return Project(query).ToPage(page, ct);
    }

    public async Task<FeedbackOut> Get(Guid id, CancellationToken ct)
    {
        var row = await Read(id, ct);
        // The sender and the product team read it; anyone else is told it does not exist.
        if (row.CreatedBy.Id != caller.UserId && !caller.Has(Permissions.FeedbackManage)) throw Problems.NotFound();
        return row;
    }

    public async Task<FeedbackOut> Triage(Guid id, int expectedVersion, FeedbackTriage body, CancellationToken ct)
    {
        // Locked, so of two answers sent with the same If-Match only the first passes the check.
        var row = await db.Feedbacks.FromSql($"SELECT * FROM feedback WHERE id = {id} FOR UPDATE").AsTracking().Include(f => f.Status).SingleOrDefaultAsync(ct)
                  ?? throw Problems.NotFound();
        IfMatch.Check(expectedVersion, row.Version);
        var status = await db.FeedbackStatuses.FirstOrDefaultAsync(s => s.Key == body.StatusKey && s.Active, ct)
                     ?? throw Problems.Invalid("statusKey", "unknown_key", "Choose one of the feedback statuses.");
        var response = (body.Response ?? "").Trim();
        if (response.Length > 5000) throw Problems.Invalid("response", "length", "Write at most 5000 characters.");
        if (status.Kind == "closed" && response.Length == 0)
            throw Problems.Invalid("response", "required", "Tell the sender why, before you close it.");
        var before = new { status = row.Status.Key, responded = row.Response.Length > 0 };
        var answerChanged = response != row.Response;
        row.StatusId = status.Id;
        if (answerChanged)
        {
            row.Response = response;
            row.RespondedById = caller.UserId;
            row.RespondedAt = clock.GetUtcNow().UtcDateTime;
        }
        row.Version += 1;
        await db.SaveChangesAsync(ct);
        // The outbox event lets the collaboration module notify the sender (COL-02).
        await auditor.Record(new AuditEntry("feedback.triaged", "feedback", row.Id, $"Feedback {row.Number}",
            "Changed the feedback's status", Before: before, After: new { status = status.Key, responded = response.Length > 0 },
            Payload: new { feedbackId = row.Id, recipientId = row.CreatedById, statusKey = status.Key, answerChanged }), ct);
        return await Read(row.Id, ct);
    }

    private async Task<FeedbackOut> Read(Guid id, CancellationToken ct) =>
        await Project(db.Feedbacks.Where(f => f.Id == id)).FirstOrDefaultAsync(ct) ?? throw Problems.NotFound();

    private static IQueryable<FeedbackOut> Project(IQueryable<Entity> query) => query
        .OrderByDescending(f => f.CreatedAt).ThenByDescending(f => f.Id)
        .Select(f => new FeedbackOut(
            f.Id, f.Number, f.Category.Key, f.Status.Key, f.Status.Kind ?? "open", f.Title, f.Description, f.PagePath, f.AppVersion,
            new NamedRef(f.CreatedBy.Id, f.CreatedBy.Name), f.CreatedAt, f.Response,
            f.RespondedBy == null ? null : new NamedRef(f.RespondedBy.Id, f.RespondedBy.Name), f.RespondedAt, f.Version));

    /// <summary>Keeps the path only: a query string or fragment can carry a search or a record's content.</summary>
    private static string CleanPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/')) return "";
        var cut = path.IndexOfAny(['?', '#']);
        return Limit(cut >= 0 ? path[..cut] : path, 500);
    }

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];
}

public sealed class FeedbackModule : IModule
{
    public static void AddServices(IServiceCollection services) => services.AddScoped<FeedbackLogic>();

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var group = api.MapGroup("/feedback").WithTags("Feedback");

        group.MapPost("", async (FeedbackCreate body, FeedbackLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Create(body, ct)))
            .RequirePermission(Permissions.FeedbackCreate)
            .WithName("createFeedback")
            .WithSummary("Send feedback")
            .WithDescription("Sends an idea, an improvement or something that looks wrong to the product team. At most FEEDBACK_PER_HOUR a person in an hour, then 429 `rate_limited`. Errors: `validation_error` (422) for an unknown category or a title or text of the wrong length.");

        group.MapGet("/mine", (int? limit, int? offset, FeedbackLogic logic, Settings settings, CancellationToken ct) =>
                logic.Mine(Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.FeedbackCreate)
            .WithName("listMyFeedback")
            .WithSummary("List what you sent")
            .WithDescription("The caller's own feedback, newest first, with its status and the team's answer.");

        group.MapGet("", (string? status, string? category, string? statusKind, int? limit, int? offset, FeedbackLogic logic, Settings settings, CancellationToken ct) =>
                logic.List(status, category, statusKind, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.FeedbackManage)
            .WithName("listFeedback")
            .WithSummary("List all feedback")
            .WithDescription("Everyone's feedback, newest first, filtered by status key, category key or status kind (open or closed).");

        group.MapGet("/{id:guid}", (Guid id, FeedbackLogic logic, CancellationToken ct) => logic.Get(id, ct))
            .RequirePerson()
            .WithName("getFeedback")
            .WithSummary("Read one piece of feedback")
            .WithDescription("Readable by its sender and by holders of `feedback.manage`; anyone else gets 404 `not_found`.");

        group.MapPatch("/{id:guid}", (Guid id, FeedbackTriage body, HttpContext http, FeedbackLogic logic, CancellationToken ct) =>
                logic.Triage(id, IfMatch.Required(http), body, ct))
            .RequirePermission(Permissions.FeedbackManage)
            .WithName("triageFeedback")
            .WithSummary("Decide on feedback")
            .WithDescription("Sets the status and the answer the sender sees, and notifies the sender. A closed status needs an answer. Errors: `stale_write` (409) when If-Match names an old version.");
    }
}
