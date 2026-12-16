using System.Collections;
using System.Globalization;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Cases;

/// <summary>
/// A vocabulary list the cases rules read: its table and whether its kind is sent (an
/// urgency's never is, NFR-03). The six lists below are the only instances, so a table name
/// in the SQL built from one is always one of these constants.
/// </summary>
public sealed class VocabList
{
    private VocabList(string name, bool sendsKind = true) => (Name, SendsKind) = (name, sendsKind);

    public string Name { get; }
    public string Table => Name;
    public bool SendsKind { get; }

    public static readonly VocabList Urgency = new("urgency", sendsKind: false);
    public static readonly VocabList Team = new("team");
    public static readonly VocabList SubStatus = new("case_sub_status");
    public static readonly VocabList DismissalReason = new("dismissal_reason");
    public static readonly VocabList CloseReason = new("close_reason");
    public static readonly VocabList Effort = new("effort_size");
}

public sealed class VocabRow
{
    public Guid Id { get; init; }
    public string Key { get; init; } = "";
    public string? Kind { get; init; }
}

public sealed class LabelRow
{
    public string Key { get; init; } = "";
    public string? Kind { get; init; }
    public string? Language { get; init; }
    public string? Text { get; init; }
    public bool IsOriginal { get; init; }
}

/// <summary>Extra members of a problem (currentVersion, validKeys, the sign-off counts), carried in the exception's Data.</summary>
public static class CaseProblems
{
    public static ProblemException With(this ProblemException problem, string member, object? value)
    {
        problem.Data[member] = value;
        return problem;
    }

    /// <summary>
    /// The cases group's filter: a problem carrying extra members is written with them at the
    /// top level, as Django's answers_problems did.
    /// </summary>
    public static async ValueTask<object?> Filter(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (ProblemException problem) when (problem.Data.Count > 0)
        {
            var body = new Dictionary<string, object?>
            {
                ["title"] = ReasonPhrases.GetReasonPhrase(problem.Status),
                ["status"] = problem.Status,
                ["detail"] = problem.Detail,
                ["code"] = problem.Code,
            };
            foreach (DictionaryEntry entry in problem.Data) body[(string)entry.Key] = entry.Value;
            return Results.Json(body, JsonOptions.Api, Problems.ContentType, problem.Status);
        }
    }
}

/// <summary>
/// What every case workflow rule shares (CAS-02 to CAS-08): finding the case, If-Match, the
/// facts the guards read, <see cref="Transition"/> (the one way a case changes category), the
/// vocabulary lookups and the case as every move answers it. A case is addressed by its change
/// (one per change, CAS-01); a missing case and a missing change are the same 404.
/// </summary>
public sealed class CaseCore(AppDb db, Caller caller, Auditor auditor, TimeProvider clock)
{
    public const string SubjectType = "change_case";
    public const string Moved = "case.moved";

    public DateTime Now => clock.GetUtcNow().UtcDateTime;

    // --- Loaders ---

    /// <summary>The case for that change, or 404. forUpdate locks the row until the request's transaction ends, so two writes queue.</summary>
    public async Task<ChangeCase> Load(Guid changeId, bool forUpdate, CancellationToken ct)
    {
        if (forUpdate) await db.Database.ExecuteSqlAsync($"SELECT 1 FROM change_case WHERE change_id = {changeId} FOR UPDATE", ct);
        var query = db.ChangeCases.Include(c => c.Change).Where(c => c.ChangeId == changeId);
        return await (forUpdate ? query.AsTracking() : query).FirstOrDefaultAsync(ct) ?? throw Problems.NotFound();
    }

    /// <summary>Every case write names the version it read. No If-Match is refused like a stale one, carrying the current version.</summary>
    public static void CheckVersion(int? expected, int current, string detail = "Someone changed this case first. Reload it and try again.")
    {
        if (expected != current) throw Problems.Of("stale_write", detail).With("currentVersion", current);
    }

    /// <summary>The version in If-Match, or null when it is missing or unreadable.</summary>
    public static int? IfMatchOf(HttpContext http)
    {
        var raw = http.Request.Headers.IfMatch.ToString().Trim().Replace("W/", "", StringComparison.Ordinal).Trim('"');
        return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : null;
    }

    // --- What the guards read ---

    /// <summary>
    /// The guards' facts for the case in one query, the counts read from the database and what
    /// a move supplies (owner, reasons, the requester) read off the case as the caller set it.
    /// </summary>
    public async Task<CaseFacts> Facts(ChangeCase c, Guid? actor, CancellationToken ct)
    {
        var counted = await db.ChangeCases.Where(x => x.Id == c.Id).Select(x => new
        {
            Open = x.Actions.Count(a => a.DoneAt == null && a.RemovedAt == null),
            Clean = x.Evidences.Count(e => e.RemovedAt == null && e.ScanState == "clean"),
            Why = x.ImpactAssessment != null && x.ImpactAssessment.Saved,
        }).SingleAsync(ct);
        var closeKind = c.CloseReasonId is null ? null
            : await db.CloseReasons.Where(r => r.Id == c.CloseReasonId).Select(r => r.Kind).SingleAsync(ct);
        return new CaseFacts(c.OwnerId is not null, c.DismissedReasonId is not null, counted.Why, counted.Open, counted.Clean,
            c.SignoffRequestedById, actor, closeKind);
    }

    // --- The one way a case changes category ---

    /// <summary>
    /// Moves the case if the state machine allows it, or throws its refusal. The caller sets
    /// what its move changes first; this saves it with the new category and a raised version,
    /// and writes the case_transition row and the audit row in the request's transaction
    /// (CAS-08). The note stays on the ledger row, never in the audit values.
    /// </summary>
    public async Task Transition(ChangeCase c, string to, CancellationToken ct, string note = "",
        IReadOnlyDictionary<string, object?>? audit = null, Guid? stepUpEventId = null, Notice? notify = null)
    {
        var from = c.Status;
        CaseState.Check(from, to, await Facts(c, caller.UserId, ct));
        c.Status = to;
        c.Version += 1;
        c.UpdatedAt = Now;
        db.CaseTransitions.Add(new CaseTransition
        {
            Id = Guid.CreateVersion7(), CaseId = c.Id, FromStatus = from, ToStatus = to, At = Now, Note = note, ByUserId = caller.UserId,
        });
        await db.SaveChangesAsync(ct);
        var after = new Dictionary<string, object?> { ["status"] = to, ["version"] = c.Version };
        foreach (var (key, value) in audit ?? new Dictionary<string, object?>()) after[key] = value;
        await auditor.Record(new AuditEntry(Moved, SubjectType, c.Id, c.Change.Title,
            $"{caller.Label} moved a case from {from} to {to}.", Before: new { status = from }, After: after,
            Payload: new { caseId = c.Id, changeId = c.ChangeId, from, to, notify }, StepUpEventId: stepUpEventId), ct);
    }

    // --- The organisation's clock ---

    /// <summary>The organisation's time zone and its today: due dates, absences and reminders are judged on its calendar.</summary>
    public async Task<(TimeZoneInfo Zone, DateOnly Today)> OrgClock(CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await db.Organisations.Select(o => o.Timezone).SingleAsync(ct));
        return (zone, DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Now, zone)));
    }

    // --- People ---

    /// <summary>The active members, as Django's membership filters read them.</summary>
    public IQueryable<Membership> ActiveMembers() =>
        db.Memberships.Where(m => m.DeactivatedAt == null && m.User.Status == "active" && m.User.DeactivatedAt == null);

    /// <summary>The active members whose active roles hold <paramref name="permission"/>. Permissions, never role names.</summary>
    public IQueryable<Guid> Holding(string permission) => db.Database.SqlQuery<Guid>($"""
        SELECT DISTINCT m.user_id AS "Value" FROM membership m
        JOIN app_user u ON u.id = m.user_id
        JOIN membership_role mr ON mr.membership_id = m.id
        JOIN tenant_role r ON r.id = mr.role_id
        WHERE m.deactivated_at IS NULL AND u.status = 'active' AND u.deactivated_at IS NULL AND r.active AND {permission} = ANY (r.permissions)
        """);

    // --- Vocabularies ---

    /// <summary>The active row <paramref name="key"/> names in the list, or 422 unknown_key with the valid keys. kind narrows a sub-status list to a category.</summary>
#pragma warning disable EF1003 // The table name is one of VocabList's six constants; every value is a parameter.
    public async Task<VocabRow> Row(VocabList list, string key, CancellationToken ct, string? kind = null)
    {
        var rows = kind is null
            ? await db.Database.SqlQueryRaw<VocabRow>("SELECT id AS \"Id\", key AS \"Key\", kind AS \"Kind\" FROM " + list.Table + " WHERE active ORDER BY sort_order, key").ToListAsync(ct)
            : await db.Database.SqlQueryRaw<VocabRow>("SELECT id AS \"Id\", key AS \"Key\", kind AS \"Kind\" FROM " + list.Table + " WHERE active AND kind = {0} ORDER BY sort_order, key", kind).ToListAsync(ct);
        return rows.FirstOrDefault(r => r.Key == key) ?? throw UnknownKey(list.Name + (kind is null ? "" : " of " + kind), key, rows.Select(r => r.Key).ToList(), list.Name);
    }

    public static ProblemException UnknownKey(string listName, string key, IReadOnlyList<string> valid, string vocabulary) =>
        Problems.Of("unknown_key", $"Not a {listName} key: {key}. Valid keys: {string.Join(", ", valid)}.")
            .With("vocabulary", vocabulary).With("validKeys", valid);

    /// <summary>{key, kind, label} of one row in the reader's language, or null when the record names none.</summary>
    public async Task<VocabRef?> Ref(VocabList list, Guid? id, IReadOnlyList<string> order, CancellationToken ct)
    {
        if (id is null) return null;
        var rows = await db.Database.SqlQueryRaw<LabelRow>(
            "SELECT v.key AS \"Key\", v.kind AS \"Kind\", l.language AS \"Language\", l.text AS \"Text\", coalesce(l.is_original, false) AS \"IsOriginal\" FROM "
            + list.Table + " v LEFT JOIN " + list.Table + "_label l ON l.vocabulary_id = v.id WHERE v.id = {0}", id.Value).ToListAsync(ct);
        var first = rows[0];
        return new VocabRef(first.Key, list.SendsKind ? first.Kind : null, Label(rows, order, first.Key));
    }
#pragma warning restore EF1003

    /// <summary>The one label resolver: the first language of the order that has one, then the original, then any, then the key.</summary>
    public static string Label(IReadOnlyList<LabelRow> labels, IReadOnlyList<string> order, string key)
    {
        var texts = labels.Where(l => !string.IsNullOrEmpty(l.Text) && l.Language is not null).ToList();
        foreach (var code in order)
            if (texts.FirstOrDefault(l => l.Language == code) is { } hit) return hit.Text!;
        return (texts.FirstOrDefault(l => l.IsOriginal) ?? texts.FirstOrDefault())?.Text ?? key;
    }

    /// <summary>
    /// The reader's language order: their own locale, the organisation's default language, then
    /// English. The reader is the caller, or the person named where there is no caller (an export built by the worker).
    /// </summary>
    public async Task<IReadOnlyList<string>> LanguageOrder(CancellationToken ct, Guid? readerId = null)
    {
        var order = new List<string>();
        var reader = readerId ?? caller.UserId;
        var locale = await db.AppUsers.Where(u => u.Id == reader).Select(u => u.Locale == null ? null : u.Locale.Key).FirstOrDefaultAsync(ct);
        var fallback = await db.Organisations.Select(o => o.DefaultLanguage == null ? null : o.DefaultLanguage.Key).SingleOrDefaultAsync(ct);
        foreach (var code in new[] { locale, fallback, "en" })
            if (code is not null && !order.Contains(code)) order.Add(code);
        return order;
    }

    // --- The case as every move answers it ---

    /// <summary>
    /// The case as the caller sees it: the people, the reasons labelled, the assessment and the
    /// moves the state machine allows the caller. canRequestSignoff is the same allowed-moves
    /// rule the request's guard runs (CAS-06). Shared with the change page's workflow block.
    /// </summary>
    public async Task<CasesCase> Response(Guid changeId, CancellationToken ct)
    {
        var c = await db.ChangeCases.Include(x => x.Change).FirstOrDefaultAsync(x => x.ChangeId == changeId, ct) ?? throw Problems.NotFound();
        var order = await LanguageOrder(ct);
        var people = await Names([c.OwnerId, c.TriagedById, c.DismissedById, c.SignoffRequestedById, c.SignedOffById], ct);
        var assessment = await db.ImpactAssessments.Where(a => a.CaseId == c.Id)
            .Select(a => new { a.Applies, a.Why, a.WhatMustChange, a.InternalDeadline, a.EffortId, a.Saved, a.SavedById, SavedBy = a.SavedBy == null ? null : a.SavedBy.Name, a.SavedAt, a.Version })
            .FirstOrDefaultAsync(ct);
        var facts = await Facts(c, caller.UserId, ct);
        var allowed = CaseState.Allowed(c.Status, facts);
        return new CasesCase(
            c.Id, c.ChangeId, c.Status,
            await Ref(VocabList.SubStatus, c.SubStatusId, order, ct),
            (await Ref(VocabList.Urgency, c.UrgencyId, order, ct))!,
            c.UrgencyConfirmed, c.FootprintMatch,
            people(c.OwnerId),
            await Ref(VocabList.Team, c.OwnerTeamId, order, ct),
            people(c.TriagedById), c.TriagedAt,
            await Ref(VocabList.DismissalReason, c.DismissedReasonId, order, ct),
            people(c.DismissedById), c.DismissedAt,
            people(c.SignoffRequestedById), c.SignoffRequestedAt,
            people(c.SignedOffById),
            await Ref(VocabList.CloseReason, c.CloseReasonId, order, ct),
            c.ClosedNote.Length == 0 ? null : c.ClosedNote, c.ClosedAt,
            assessment is null ? null : new CasesAssessment(
                assessment.Applies, assessment.Why.Length == 0 ? null : assessment.Why,
                assessment.WhatMustChange.Length == 0 ? null : assessment.WhatMustChange, assessment.InternalDeadline,
                await Ref(VocabList.Effort, assessment.EffortId, order, ct), assessment.Saved,
                assessment.SavedById is { } saver ? new NamedRef(saver, assessment.SavedBy!) : null, assessment.SavedAt, assessment.Version),
            facts.OpenActionCount, allowed.Contains(Category.Signoff), allowed, c.Version);
    }

    /// <summary>The names of the named people, in one query, as a lookup that answers null for nobody.</summary>
    public async Task<Func<Guid?, NamedRef?>> Names(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToList();
        var names = await db.AppUsers.Where(u => wanted.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        return id => id is { } v ? new NamedRef(v, names[v]) : null;
    }
}

/// <summary>The field checks of the cases contracts, as Django's schemas made them: lengths, and no NUL in any text.</summary>
public static class Field
{
    public static string Text(string field, string? value, int min, int max)
    {
        var text = value ?? "";
        if (text.Length < min || text.Length > max)
            throw Problems.Invalid(field, "length", min == 0 ? $"Write at most {max} characters." : $"Write {min} to {max} characters.");
        if (text.Contains('\0', StringComparison.Ordinal)) throw Problems.Invalid(field, "invalid_text", "The text holds a character that cannot be stored.");
        return text;
    }

    /// <summary>A vocabulary key: 1 to 64 characters.</summary>
    public static string Key(string field, string? value) => Text(field, value, 1, 64);

    /// <summary>An optional vocabulary key: null, or 1 to 64 characters.</summary>
    public static string? OptionalKey(string field, string? value) => value is null ? null : Key(field, value);
}

/// <summary>One person the collaboration module may tell, and why they are a candidate.</summary>
public sealed record NoticeCandidate(Guid UserId, string Reason);

/// <summary>
/// A notification the collaboration module owes, carried in the outbox payload of the write
/// that caused it (COL-02, D-34). The cases module names the kind, the record and the
/// candidates; the collaboration module applies the recipient check, preferences and the
/// delegation hop, and writes the notification and the mail. The actor is never told.
/// </summary>
public sealed record Notice(string Kind, string SubjectType, Guid SubjectId, IReadOnlyList<NoticeCandidate> Candidates, Guid? ActorId = null, object? Mail = null);
