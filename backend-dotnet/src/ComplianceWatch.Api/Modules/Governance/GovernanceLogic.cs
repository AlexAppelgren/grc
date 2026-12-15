using System.ComponentModel.DataAnnotations;
using System.ComponentModel;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Organisation;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Governance;

/// <summary>The Django settings governance reads, same names, defaults and bounds.</summary>
public sealed record GovernanceSettings(int ProblemReportsPerUserPerHour, int AgentAccessRatePerMinute, int AiGenerationOutputMaxChars)
{
    public static GovernanceSettings Load(IConfiguration config) => new(
        Env.Int(config, "PROBLEM_REPORTS_PER_USER_PER_HOUR", 30, 1, 1000),
        Env.Int(config, "AGENT_ACCESS_RATE_PER_MINUTE", 60, 1, 10_000),
        Env.Int(config, "AI_GENERATION_OUTPUT_MAX_CHARS", 20_000, 1, 1_000_000));
}

[Description("Who did it: a person, an agent or the system.")]
public sealed record AuditActorRef(
    [property: Description("user, agent or system."), AllowedValues("user", "agent", "system")] string Type,
    [property: Description("The person's or the agent's id, or null for the system.")] Guid? Id,
    [property: Description("Their name at the time, at most 200 characters.")] string Label);

[Description("One audit event: who, what, on which record, and the values before and after.")]
public sealed record AuditEventRow(
    [property: Description("The event's id.")] Guid Id,
    [property: Description("When it happened.")] DateTime CreatedAt,
    [property: Description("Who did it.")] AuditActorRef Actor,
    [property: Description("What happened, a fixed dotted key such as member.updated, at most 100 characters.")] string Action,
    [property: Description("The kind of record, at most 64 characters.")] string SubjectType,
    [property: Description("The record's id, or null.")] Guid? SubjectId,
    [property: Description("The record's name at the time, at most 500 characters.")] string SubjectTitle,
    [property: Description("One sentence on what happened, at most 1000 characters.")] string Summary,
    [property: Description("The values before, as an object."), PublishedAs(typeof(IReadOnlyDictionary<string, JsonElement>)), Component("AuditSnapshot")] JsonElement Before,
    [property: Description("The values after, as an object."), PublishedAs(typeof(IReadOnlyDictionary<string, JsonElement>)), Component("AuditSnapshot")] JsonElement After,
    [property: Description("Whether a fresh step-up confirmed it.")] bool SteppedUp);

[Description("One model call as the AI log keeps it: what for, which model, the output and its review.")]
public sealed record AiGenerationRow(
    [property: Description("The call's id.")] Guid Id,
    [property: Description("What it was for, for example so_what, answer or translation.")] string Purpose,
    [property: Description("The model.")] string Model,
    [property: Description("The model's version.")] string ModelVersion,
    [property: Description("Whether the agent reported the model rather than the app observing it.")] bool ModelMetadataReportedByAgent,
    [property: Description("The prompt template's name.")] string PromptTemplate,
    [property: Description("The prompt's hash; the prompt itself is never kept.")] string PromptHash,
    [property: Description("The kind of record it was about, or empty.")] string SubjectType,
    [property: Description("The record's id, or null.")] Guid? SubjectId,
    [property: Description("What the model wrote.")] string Output,
    [property: Description("The sources it cited.")] IReadOnlyList<AiCitation> Citations,
    [property: Description("draft until a person confirms it, then confirmed, or edited when they changed it.")] string Status,
    [property: Description("Who reviewed it, or null.")] NamedRef? ReviewedBy,
    [property: Description("When, or null.")] DateTime? ReviewedAt,
    [property: Description("A reader's verdict on an answer, or empty.")] string Feedback,
    [property: Description("The reader's note, or empty.")] string FeedbackNote,
    [property: Description("Tokens in.")] int InputTokens,
    [property: Description("Tokens out.")] int OutputTokens,
    [property: Description("Why the model stopped, or empty.")] string StopReason,
    [property: Description("Whether the call was made for a person of the organisation rather than for the shared library.")] bool TenantScoped,
    [property: Description("When the call was made.")] DateTime CreatedAt);

[Description("A new problem report on a library record.")]
public sealed record ProblemReportBody(
    [property: Description("obligation or instrument."), AllowedValues("obligation", "instrument")] string SubjectType,
    [property: Description("The record's id.")] Guid SubjectId,
    [property: Description("What looks wrong, 1 to 4000 characters. It stays inside the organisation and reaches no audit row or log.")] string Description,
    [property: Description("The version the reader had on screen, 1 or more, or null.")] int? VersionNumber = null,
    [property: Description("The key of the language the reader read it in, at most 8 characters, or null.")] string? Language = null);

[Description("A report just filed.")]
public sealed record ProblemReportCreated(
    [property: Description("The report's id.")] Guid Id,
    [property: Description("open.")] string Status,
    [property: Description("When it was filed.")] DateTime CreatedAt);

[Description("A close of a problem report.")]
public sealed record ProblemReportClose(
    [property: Description("answered, fixed or rejected."), AllowedValues("answered", "fixed", "rejected")] string Status,
    [property: Description("Why, for the reporter, 1 to 4000 characters.")] string ResolutionNote);

[Description("A problem report with its record named.")]
public sealed record ProblemReportRow(
    [property: Description("The report's id.")] Guid Id,
    [property: Description("instrument, provision or obligation."), AllowedValues("instrument", "provision", "obligation")] string SubjectType,
    [property: Description("The record's id.")] Guid SubjectId,
    [property: Description("The record's title in the reader's language, or empty.")] string SubjectTitle,
    [property: Description("The record's reference, or empty.")] string SubjectReference,
    [property: Description("What the reporter wrote.")] string Description,
    [property: Description("The version the reporter had on screen, or null.")] int? VersionNumber,
    [property: Description("The language the reporter read it in, or null.")] string? Language,
    [property: Description("Who filed it.")] NamedRef Reporter,
    [property: Description("open, answered, fixed or rejected."), AllowedValues("open", "answered", "fixed", "rejected")] string Status,
    [property: Description("When it was filed.")] DateTime CreatedAt,
    [property: Description("Who closed it, or null while open.")] NamedRef? ClosedBy,
    [property: Description("When, or null while open.")] DateTime? ClosedAt,
    [property: Description("Why, or null while open.")] string? ResolutionNote);

[Description("One page of the audit log, newest first.")]
public sealed record AuditEventPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<AuditEventRow> Items,
    [property: Description("How many rows match in all.")] int Total);

[Description("One page of the AI log, newest first.")]
public sealed record AiGenerationPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<AiGenerationRow> Items,
    [property: Description("How many rows match in all.")] int Total);

[Description("One page of problem reports, newest first.")]
public sealed record ProblemReportPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<ProblemReportRow> Items,
    [property: Description("How many rows match in all.")] int Total);

[Description("One page of an agent access entry's calls, newest first.")]
public sealed record AgentAccessCallPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<AgentAccessCallRow> Items,
    [property: Description("How many rows match in all.")] int Total);

/// <summary>The audit log (AUD-01), the AI log (AUD-02) and problem reports (AUD-03, INV-06).</summary>
public sealed class GovernanceLogic(AppDb db, Caller caller, Auditor auditor, GovernanceSettings settings, TimeProvider clock)
{
    private static readonly string[] CloseStatuses = ["answered", "fixed", "rejected"];
    private static readonly string[] OwnPurposes = ["answer", "reason_draft", "what_applies"];

    /// <summary>The whole audit log, newest first: in the SEB edition every row is the organisation's.</summary>
    public async Task<AuditEventPage> AuditEvents(string? subjectType, Guid? subjectId, Guid? actorId, DateTimeOffset? from, DateTimeOffset? to,
        (int Limit, int Offset) page, CancellationToken ct)
    {
        if (subjectType is { Length: > 64 }) throw Problems.Invalid("subjectType", "length", "Give a subject type of at most 64 characters.");
        var query = db.AuditEvents.AsQueryable();
        if (!string.IsNullOrEmpty(subjectType)) query = query.Where(a => a.SubjectType == subjectType);
        if (subjectId is not null) query = query.Where(a => a.SubjectId == subjectId);
        if (actorId is not null) query = query.Where(a => a.ActorId == actorId);
        if (from is { } f) query = query.Where(a => a.Created >= f.UtcDateTime);
        if (to is { } t) query = query.Where(a => a.Created < t.UtcDateTime);
        query = query.OrderByDescending(a => a.Created).ThenByDescending(a => a.Id);
        var rows = await query.Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        return new AuditEventPage(rows.Select(a => new AuditEventRow(a.Id, a.Created, new AuditActorRef(a.ActorType, a.ActorId, a.ActorLabel),
            a.Action, a.SubjectType, a.SubjectId, a.SubjectTitle, a.Summary, Json(a.Before), Json(a.After), a.StepUpEventId is not null)).ToList(),
            await query.CountAsync(ct));
    }

    private sealed record AiRow(Guid Id, string Purpose, string Model, string ModelVersion, bool ModelMetadataReportedByAgent, string PromptTemplate,
        string PromptHash, string SubjectType, Guid? SubjectId, string Output, string Citations, string ReviewStatus, Guid? ReviewById,
        string? ReviewByName, DateTime? ReviewAt, string Feedback, string FeedbackNote, int InputTokens, int OutputTokens, string StopReason,
        Guid? AskerId, DateTime CreatedAt);

    /// <summary>
    /// The AI log, newest first. A library "So what?" is shared, so its review state is read
    /// from the organisation's case for the change (D-62): the newest draft logged by the time
    /// the case confirmed it reads confirmed, or edited when the words were changed; any other
    /// draft reads draft. The status filter reads that state.
    /// </summary>
    public async Task<AiGenerationPage> AiGenerations(string? purpose, string? status, Guid? subjectId, (int Limit, int Offset) page, CancellationToken ct)
    {
        if (purpose is { Length: > 32 }) throw Problems.Invalid("purpose", "length", "Give a purpose of at most 32 characters.");
        if (status is { Length: > 16 }) throw Problems.Invalid("status", "length", "Give a status of at most 16 characters.");
        var cap = settings.AiGenerationOutputMaxChars;
        var rows = db.Database.SqlQuery<AiRow>($"""
            WITH g AS (
                SELECT a.*, c.so_what_confirmed_at AS case_confirmed_at, c.so_what_text AS case_text,
                       c.so_what_confirmed_by_id AS case_reviewer_id, cu.name AS case_reviewer_name
                FROM ai_generation a
                LEFT JOIN LATERAL (
                    SELECT so_what_confirmed_at, so_what_text, so_what_confirmed_by_id FROM change_case
                    WHERE change_id = a.subject_id AND so_what_confirmed ORDER BY id LIMIT 1
                ) c ON a.purpose = 'so_what'
                LEFT JOIN app_user cu ON cu.id = c.so_what_confirmed_by_id
            ), r AS (
                SELECT g.*, (g.purpose = 'so_what' AND g.case_confirmed_at >= g.created_at AND NOT EXISTS (
                    SELECT 1 FROM ai_generation s WHERE s.purpose = 'so_what' AND s.subject_id = g.subject_id
                      AND s.created_at <= g.case_confirmed_at
                      AND (s.created_at > g.created_at OR (s.created_at = g.created_at AND s.id < g.id)))) AS settled
                FROM g
            )
            SELECT r.id AS "Id", r.purpose AS "Purpose", r.model AS "Model", r.model_version AS "ModelVersion",
                   r.model_metadata_reported_by_agent AS "ModelMetadataReportedByAgent", r.prompt_template AS "PromptTemplate",
                   r.prompt_hash AS "PromptHash", r.subject_type AS "SubjectType", r.subject_id AS "SubjectId", r.output AS "Output",
                   r.citations::text AS "Citations",
                   CASE WHEN r.settled AND left(r.case_text, {cap}) = r.output THEN 'confirmed' WHEN r.settled THEN 'edited'
                        WHEN r.purpose = 'so_what' THEN 'draft' ELSE r.status END AS "ReviewStatus",
                   CASE WHEN r.settled THEN r.case_reviewer_id WHEN r.purpose = 'so_what' THEN NULL ELSE r.reviewed_by_id END AS "ReviewById",
                   CASE WHEN r.settled THEN r.case_reviewer_name WHEN r.purpose = 'so_what' THEN NULL ELSE ru.name END AS "ReviewByName",
                   CASE WHEN r.settled THEN r.case_confirmed_at WHEN r.purpose = 'so_what' THEN NULL ELSE r.reviewed_at END AS "ReviewAt",
                   r.feedback AS "Feedback", r.feedback_note AS "FeedbackNote", r.input_tokens AS "InputTokens", r.output_tokens AS "OutputTokens",
                   r.stop_reason AS "StopReason", r.asker_id AS "AskerId", r.created_at AS "CreatedAt"
            FROM r LEFT JOIN app_user ru ON ru.id = r.reviewed_by_id
            """);
        if (!string.IsNullOrEmpty(purpose)) rows = rows.Where(r => r.Purpose == purpose);
        if (!string.IsNullOrEmpty(status)) rows = rows.Where(r => r.ReviewStatus == status);
        if (subjectId is not null) rows = rows.Where(r => r.SubjectId == subjectId);
        rows = rows.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id);
        var items = await rows.Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        return new AiGenerationPage(items.Select(r => new AiGenerationRow(r.Id, r.Purpose, r.Model, r.ModelVersion, r.ModelMetadataReportedByAgent,
            r.PromptTemplate, r.PromptHash, r.SubjectType, r.SubjectId, r.Output,
            JsonSerializer.Deserialize<List<AiCitation>>(r.Citations, JsonOptions.Api) ?? [], r.ReviewStatus,
            r.ReviewById is { } by ? new NamedRef(by, r.ReviewByName ?? "") : null, r.ReviewAt, r.Feedback, r.FeedbackNote,
            r.InputTokens, r.OutputTokens, r.StopReason, OwnPurposes.Contains(r.Purpose), r.CreatedAt)).ToList(), await rows.CountAsync(ct));
    }

    /// <summary>
    /// "This looks wrong" (INV-06, AUD-03): a reader files a report and never edits the
    /// library. What they wrote reaches no audit row, outbox payload or log line.
    /// </summary>
    public async Task<ProblemReportCreated> Report(ProblemReportBody body, CancellationToken ct)
    {
        var stableKey = body.SubjectType switch
        {
            "obligation" => await db.Obligations.Where(o => o.Id == body.SubjectId).Select(o => o.StableKey).FirstOrDefaultAsync(ct),
            "instrument" => await db.Instruments.Where(i => i.Id == body.SubjectId).Select(i => i.StableKey).FirstOrDefaultAsync(ct),
            _ => throw Problems.Invalid("subjectType", "unknown_kind", "Report a problem with an obligation or an instrument."),
        } ?? throw Problems.NotFound();
        var text = body.Description.Trim();
        if (text.Length == 0) throw Problems.Of("description_required", "Say what looks wrong, so a colleague can check it.");
        if (text.Length > 4000) throw Problems.Invalid("description", "length", "Write at most 4000 characters.");
        if (body.VersionNumber is < 1) throw Problems.Of("invalid_value", "A version number starts at 1.");
        if (body.Language is not null && !await db.Languages.AnyAsync(l => l.Key == body.Language && l.Active, ct))
            throw Problems.Of("unknown_key", $"'{body.Language}' is not a content language.");
        var uid = caller.RequireUserId();
        var now = clock.GetUtcNow().UtcDateTime;
        // Each report is a ten-year row and audit row, so reports are bounded per person per hour (ACC-09).
        if (await db.ProblemReports.CountAsync(r => r.ReporterId == uid && r.CreatedAt > now.AddHours(-1), ct) >= settings.ProblemReportsPerUserPerHour)
            throw Problems.Of("rate_limited", "You have filed many reports in the last hour. Try again later.");
        var report = new ProblemReport
        {
            Id = Guid.CreateVersion7(), SubjectType = body.SubjectType, SubjectId = body.SubjectId, Text = text, VersionNumber = body.VersionNumber,
            Status = "open", ResolutionNote = "", CreatedAt = now, LanguageId = body.Language, ReporterId = uid,
        };
        db.ProblemReports.Add(report);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("library.problem_reported", body.SubjectType, body.SubjectId, stableKey,
            $"Reported a problem with {stableKey}.", After: new { reportId = report.Id.ToString(), versionNumber = body.VersionNumber, language = body.Language }), ct);
        return new ProblemReportCreated(report.Id, report.Status, report.CreatedAt);
    }

    /// <summary>A proposals.create holder reads every report; everyone else their own.</summary>
    public async Task<ProblemReportPage> Reports(string? status, string? subjectType, Guid? subjectId, (int Limit, int Offset) page, CancellationToken ct)
    {
        var query = db.ProblemReports.AsQueryable();
        if (!caller.Has(Permissions.ProposalsCreate)) query = query.Where(r => r.ReporterId == caller.UserId);
        if (!string.IsNullOrEmpty(status)) query = query.Where(r => r.Status == status);
        if (!string.IsNullOrEmpty(subjectType)) query = query.Where(r => r.SubjectType == subjectType);
        if (subjectId is not null) query = query.Where(r => r.SubjectId == subjectId);
        query = query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);
        var rows = await query.Include(r => r.Reporter).Include(r => r.ClosedBy).Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        return new ProblemReportPage(await Rows(rows, ct), await query.CountAsync(ct));
    }

    public async Task<ProblemReportRow> Close(Guid id, ProblemReportClose body, CancellationToken ct)
    {
        if (!CloseStatuses.Contains(body.Status)) throw Problems.Invalid("status", "unknown_key", "Close it as answered, fixed or rejected.");
        var report = await db.ProblemReports.FromSql($"SELECT * FROM problem_report WHERE id = {id} FOR UPDATE").AsTracking()
            .Include(r => r.Reporter).SingleOrDefaultAsync(ct) ?? throw Problems.NotFound();
        var uid = caller.RequireUserId();
        if (report.ReporterId != uid && !caller.Has(Permissions.ProposalsCreate))
            throw new ProblemException(403, "permission_denied",
                "Only the person who filed this report, or a colleague who may propose library changes, can close it.") { RequiredPermission = Permissions.ProposalsCreate };
        if (report.Status != "open") throw new ProblemException(409, "already_closed", "This report is already closed.");
        var note = body.ResolutionNote.Trim();
        if (note.Length == 0) throw Problems.Of("note_required", "Say why you are closing it, so the reporter knows.");
        if (note.Length > 4000) throw Problems.Invalid("resolutionNote", "length", "Write at most 4000 characters.");
        var now = clock.GetUtcNow().UtcDateTime;
        // A close is an audit row kept for ten years: bounded per person per hour (ACC-09).
        if (await db.ProblemReports.CountAsync(r => r.ClosedById == uid && r.ClosedAt > now.AddHours(-1), ct) >= settings.ProblemReportsPerUserPerHour)
            throw Problems.Of("rate_limited", "You have closed many reports in the last hour. Try again later.");
        report.Status = body.Status;
        report.ResolutionNote = note;
        report.ClosedById = uid;
        report.ClosedAt = now;
        await db.SaveChangesAsync(ct);
        var row = (await Rows([await db.ProblemReports.Include(r => r.Reporter).Include(r => r.ClosedBy).SingleAsync(r => r.Id == id, ct)], ct))[0];
        await auditor.Record(new AuditEntry("problem_report.closed", "problem_report", report.Id,
            $"Problem report on {(row.SubjectReference.Length > 0 ? row.SubjectReference : report.SubjectType)}",
            $"Closed a problem report as {body.Status}.", new { status = "open" }, new { status = body.Status }), ct);
        return row;
    }

    private async Task<List<ProblemReportRow>> Rows(List<ProblemReport> reports, CancellationToken ct)
    {
        var order = await Labels.Order(db, caller.UserId, ct);
        var ids = reports.Select(r => r.SubjectId).ToList();
        var obligations = await db.Obligations.Where(o => ids.Contains(o.Id))
            .Select(o => new
            {
                o.Id, o.RefLabel, Short = o.Instrument.ShortName != "" ? o.Instrument.ShortName : o.Instrument.OfficialRef,
            }).ToListAsync(ct);
        var titles = await db.ObligationTitles.Where(t => ids.Contains(t.ObligationId))
            .Select(t => new { t.ObligationId, t.LanguageId, t.Text, t.IsOriginal }).ToListAsync(ct);
        var instruments = await db.Instruments.Where(i => ids.Contains(i.Id)).Select(i => new { i.Id, i.ShortName, i.OfficialRef }).ToListAsync(ct);
        return reports.Select(r =>
        {
            var (title, reference) = ("", "");
            if (obligations.FirstOrDefault(o => o.Id == r.SubjectId) is { } o)
            {
                title = Labels.Of(titles.Where(t => t.ObligationId == o.Id).Select(t => (t.LanguageId, t.Text, t.IsOriginal)), order, "");
                reference = $"{o.Short}, {o.RefLabel}";
            }
            else if (instruments.FirstOrDefault(i => i.Id == r.SubjectId) is { } i)
            {
                (title, reference) = (i.ShortName, i.OfficialRef);
            }
            var closed = r.Status != "open";
            return new ProblemReportRow(r.Id, r.SubjectType, r.SubjectId, title, reference, r.Text, r.VersionNumber, r.LanguageId,
                new NamedRef(r.Reporter.Id, r.Reporter.Name), r.Status, r.CreatedAt,
                closed && r.ClosedBy is { } by ? new NamedRef(by.Id, by.Name) : null, r.ClosedAt, closed ? r.ResolutionNote : null);
        }).ToList();
    }

    /// <summary>An entry's access log, newest first (ACC-08). A missing entry is 404.</summary>
    public async Task<AgentAccessCallPage> Calls(Guid entryId, (int Limit, int Offset) page, CancellationToken ct)
    {
        if (!await db.AgentAccesses.AnyAsync(a => a.Id == entryId, ct)) throw Problems.NotFound();
        var query = db.AgentAccessCalls.Where(c => c.AgentAccessId == entryId).OrderByDescending(c => c.At).ThenByDescending(c => c.Id);
        var rows = await query.Skip(page.Offset).Take(page.Limit)
            .Select(c => new { Call = c, Machine = c.MachinePrincipal.Name, Person = c.ActingUser }).ToListAsync(ct);
        return new AgentAccessCallPage(rows.Select(r => new AgentAccessCallRow(r.Call.Id, r.Call.At,
            new AgentAccessCredentialRef(r.Call.MachinePrincipalId, r.Machine, r.Person is null ? "service" : "personal"),
            r.Person is { } p ? new NamedRef(p.Id, p.Name) : null, r.Call.Tool,
            JsonSerializer.Deserialize<Dictionary<string, List<string>>>(r.Call.Filters) ?? [], r.Call.RecordCount, r.Call.Scopes,
            new AgentAccessCallScope(r.Call.ScopeNarrowed, JsonSerializer.Deserialize<Dictionary<string, List<string>>>(r.Call.ScopeTerms) ?? []),
            r.Call.DurationMs, r.Call.Status)).ToList(), await query.CountAsync(ct));
    }

    private static JsonElement Json(string value)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrEmpty(value) ? "{}" : value);
        return doc.RootElement.Clone();
    }
}
