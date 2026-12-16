using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Organisation;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Me;

/// <summary>A module's contribution to the counts behind Today's "Decide now" panel. Each module counts its own rows.</summary>
public interface IMeCounter
{
    Task<IReadOnlyDictionary<string, int>> Count(Caller caller, CancellationToken ct);
}

[Description("The signed-in person, the organisation, their roles and the permissions those roles grant.")]
public sealed record Me(
    MeUser User,
    MeOrganisation Organisation,
    [property: Description("The keys of the person's roles: the system roles set from their Entra ID app roles and the custom roles an administrator gave them here.")] IReadOnlyList<string> Roles,
    [property: Description("The keys of the person's library team roles, if any.")] IReadOnlyList<string> PlatformRoles,
    [property: Description("Every permission the roles grant. Screens decide what to offer from these, never from a role's key.")] IReadOnlyList<string> Permissions,
    [property: Description("Until when a step-up stays fresh, or null when there is none.")] DateTimeOffset? StepUpValidUntil,
    [property: Description("Counts for Today's decide-now panel.")] MeCounts Counts,
    [property: Description("When the person last marked the library as seen, or null.")] DateTime? LastVisitAt,
    [property: Description("The person's notification switches, each on unless they turned it off; null for a person without a membership.")] MembershipNotificationPrefs? NotificationPrefs,
    [property: Description("The active departments (business areas, business units and functions) the person heads, by name.")] IReadOnlyList<NamedRef> HeadOf);

[Description("What waits for the person on Today's decide-now panel, each count 0 or more and 0 for what their permissions do not reach.")]
public sealed record MeCounts(
    [property: Description("New changes waiting for triage, for holders of cases.triage.")] int Triage,
    [property: Description("Open library proposals the organisation made, for holders of proposals.create.")] int Proposals,
    [property: Description("Open cases the person owns.")] int AssignedToMe,
    [property: Description("The person's unread notifications.")] int UnreadNotifications,
    [property: Description("Cases waiting for a sign-off the person may give (never their own request), for holders of cases.signoff.")] int Signoffs,
    [property: Description("Risk acceptances waiting for an approval the person may give, for holders of risk.accept.approve.")] int RiskAcceptances,
    [property: Description("Always 0: the SEB edition has no support access.")] int SupportAccessRequests,
    [property: Description("Requests for tenant reach the person may decide (never their own), for holders of security.manage.")] int TenantReachRequests)
{
    public static MeCounts From(IReadOnlyDictionary<string, int> c) => new(c.GetValueOrDefault("triage"), c.GetValueOrDefault("proposals"),
        c.GetValueOrDefault("assignedToMe"), c.GetValueOrDefault("unreadNotifications"), c.GetValueOrDefault("signoffs"),
        c.GetValueOrDefault("riskAcceptances"), 0, c.GetValueOrDefault("tenantReachRequests"));
}

[Description("The signed-in person.")]
public sealed record MeUser(
    [property: Description("The person's id.")] Guid Id,
    [property: Description("Their address, from Entra ID.")] string Email,
    [property: Description("Their name, from Entra ID.")] string Name,
    [property: Description("The key of the language they read in, for example sv, or null for the organisation's default.")] string? Locale);

[Description("The organisation: SEB.")]
public sealed record MeOrganisation(
    [property: Description("The organisation's id.")] Guid Id,
    [property: Description("Its name.")] string Name,
    [property: Description("Its IANA timezone, for example Europe/Stockholm, which decides what today is.")] string Timezone);

[Description("A person's notification switches. Each is on unless they turned it off.")]
public sealed record MembershipNotificationPrefs(
    [property: Description("Mail when work is assigned to them.")] bool Assignments = true,
    [property: Description("Mail when someone mentions them.")] bool Mentions = true,
    [property: Description("Mail before something they own is due.")] bool Reminders = true,
    [property: Description("The weekly briefing.")] bool WeeklyBriefing = true,
    [property: Description("The weekly digest.")] bool WeeklyDigest = true);

[Description("The switches to change; a switch left out or null keeps its value. Any other key is refused with unknown_key.")]
public sealed record MembershipNotificationPrefsPatch(
    [property: Description("Mail when work is assigned to them, or null to keep.")] bool? Assignments = null,
    [property: Description("Mail when someone mentions them, or null to keep.")] bool? Mentions = null,
    [property: Description("Mail before something they own is due, or null to keep.")] bool? Reminders = null,
    [property: Description("The weekly briefing, or null to keep.")] bool? WeeklyBriefing = null,
    [property: Description("The weekly digest, or null to keep.")] bool? WeeklyDigest = null)
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; init; }
}

[Description("Changes to your own profile. A field left out or null keeps its value.")]
public sealed record MePatch(
    [property: Description("Your name, 1 to 200 characters. Entra ID sets it again at your next sign-in.")] string? Name = null,
    [property: Description("The key of an active language to read in, at most 8 characters, for example sv.")] string? Locale = null,
    [property: Description("Notification switches to change.")] MembershipNotificationPrefsPatch? NotificationPrefs = null);

[Description("A live browser session of a person.")]
public sealed record SessionOut(
    [property: Description("The session's id.")] Guid Id,
    [property: Description("Whether it is the session making this request.")] bool Current,
    [property: Description("When it began.")] DateTime CreatedAt,
    [property: Description("When it was last used, to the minute.")] DateTime LastSeenAt,
    [property: Description("The address it began from, or null.")] string? Ip,
    [property: Description("The browser it began in, at most 400 characters.")] string UserAgent);

[Description("Your absence: the last day away, your delegate, and whether you are away today.")]
public sealed record MeOutOfOffice(
    [property: Description("The last day you are away, on the organisation's calendar, or null.")] DateOnly? UntilDate,
    [property: Description("The person your notices go to while you are away, or null.")] NamedRef? Delegate,
    [property: Description("Whether you are away today with a delegate.")] bool Away);

[Description("Go away until a day with a delegate, or send both null to come back early.")]
public sealed record MeOutOfOfficeBody(
    [property: Description("The last day you are away, today or later, or null to end the absence.")] DateOnly? UntilDate,
    [property: Description("Another active member who holds every approve permission you hold, or null to end the absence.")] Guid? DelegateId);

/// <summary>Sessions as a person and an administrator see and end them (ID-04, ID-08).</summary>
public sealed class SessionLogic(AppDb db, Caller caller, Auditor auditor, TimeProvider clock, IHttpContextAccessor http)
{
    public async Task<IReadOnlyList<SessionOut>> Live(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var rows = await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastSeenAt).ThenByDescending(s => s.Id).ToListAsync(ct);
        return rows.Select(s => new SessionOut(s.Id, s.Id == caller.SessionId, s.CreatedAt, s.LastSeenAt, s.Ip?.ToString(), s.UserAgent)).ToList();
    }

    /// <summary>
    /// Ends a session once, with a security log row and an audit row: one conditional update,
    /// so of two requests ending the same session only one writes the rows.
    /// </summary>
    public async Task<bool> Revoke(Guid sessionId, string reason, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var changed = await db.UserSessions.Where(s => s.Id == sessionId && s.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAt, now).SetProperty(s => s.RevokedReason, reason), ct);
        if (changed == 0) return false;
        var user = await db.UserSessions.Where(s => s.Id == sessionId).Select(s => new { s.User.Id, s.User.Name, s.User.Email }).SingleAsync(ct);
        var request = http.HttpContext?.Request;
        db.LoginEvents.Add(new Data.Entities.LoginEvent
        {
            OccurredAt = now, Email = user.Email, Method = "entra", Event = "session_revoked", Success = true, FailureReason = reason,
            Ip = http.HttpContext?.Connection.RemoteIpAddress, UserAgent = Limit(request?.Headers.UserAgent.ToString() ?? "", 400), UserId = user.Id,
        });
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("session.revoked", "user_session", sessionId, user.Name, $"Session revoked ({reason}).",
            After: new { reason }), ct);
        return true;
    }

    public async Task<int> RevokeAll(Guid userId, string reason, CancellationToken ct)
    {
        var ids = await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAt == null)
            .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id).Select(s => s.Id).ToListAsync(ct);
        var revoked = 0;
        foreach (var id in ids) if (await Revoke(id, reason, ct)) revoked++;
        return revoked;
    }

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];
}

public sealed class MeLogic(AppDb db, Caller caller, Auditor auditor, Settings settings, OrganisationSettings orgSettings,
    TimeProvider clock, SessionLogic sessions, IEnumerable<IMeCounter> counters)
{
    public async Task<Me> Read(CancellationToken ct)
    {
        var uid = caller.RequireUserId();
        var user = await db.AppUsers.Where(u => u.Id == uid)
            .Select(u => new MeUser(u.Id, u.Email, u.Name, u.Locale == null ? null : u.Locale.Key))
            .SingleAsync(ct);
        var org = await db.Organisations.Select(o => new MeOrganisation(o.Id, o.Name, o.Timezone)).SingleAsync(ct);
        var membership = await db.Memberships.Where(m => m.UserId == uid && m.DeactivatedAt == null)
            .Select(m => new { m.Id, m.LastVisitAt, m.NotificationPrefs }).FirstOrDefaultAsync(ct);
        var roles = membership is null ? [] : await db.MembershipRoles.Where(mr => mr.MembershipId == membership.Id)
            .Select(mr => mr.Role.Key).OrderBy(k => k).ToListAsync(ct);
        var platformRoles = await db.PlatformRoleAssignments.Where(a => a.UserId == uid)
            .Join(db.PlatformRoles, a => a.RoleId, r => r.Id, (_, r) => r.Key).OrderBy(k => k).ToListAsync(ct);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var counter in counters)
            foreach (var (key, value) in await counter.Count(caller, ct)) counts[key] = counts.GetValueOrDefault(key) + value;
        var headOf = membership is null ? [] : await db.OrgUnits
            .Where(u => u.HeadUserId == uid && u.Active && OrgUnitKinds.Departments.Contains(u.Kind))
            .OrderBy(u => u.Name).ThenBy(u => u.Id).Select(u => new NamedRef(u.Id, u.Name)).ToListAsync(ct);
        var validUntil = caller.StepUpAt?.AddMinutes(settings.StepUpFreshnessMinutes);
        return new Me(user, org, roles, platformRoles, caller.Permissions.Order(StringComparer.Ordinal).ToList(),
            validUntil > clock.GetUtcNow() ? validUntil : null, MeCounts.From(counts), membership?.LastVisitAt,
            membership is null ? null : Prefs(membership.NotificationPrefs), headOf);
    }

    /// <summary>The person's own name, language and switches, in one audit event with before and after (ID-01).</summary>
    public async Task<Me> Update(MePatch body, CancellationToken ct)
    {
        var uid = caller.RequireUserId();
        var user = await db.AppUsers.AsTracking().Include(u => u.Locale).SingleAsync(u => u.Id == uid, ct);
        var locale = user.Locale?.Key;
        var before = new Dictionary<string, object?> { ["name"] = user.Name, ["locale"] = locale };
        var after = new Dictionary<string, object?>();
        Data.Entities.Membership? membership = null;
        MembershipNotificationPrefs? prefs = null;
        if (body.NotificationPrefs is { } patch)
        {
            if (patch.Unknown is { Count: > 0 }) throw Problems.Of("unknown_key", "Unknown notification preference.");
            membership = await db.Memberships.AsTracking().FirstOrDefaultAsync(m => m.UserId == uid && m.DeactivatedAt == null, ct)
                         ?? throw Problems.NotFound();
            var current = Prefs(membership.NotificationPrefs);
            before["notificationPrefs"] = current;
            prefs = new MembershipNotificationPrefs(
                patch.Assignments ?? current.Assignments, patch.Mentions ?? current.Mentions, patch.Reminders ?? current.Reminders,
                patch.WeeklyBriefing ?? current.WeeklyBriefing, patch.WeeklyDigest ?? current.WeeklyDigest);
        }
        if (body.Name is not null)
        {
            var name = body.Name.Trim();
            if (name.Length == 0) throw Problems.Of("name_required", "Enter your name.");
            if (name.Length > 200) throw Problems.Invalid("name", "length", "Give a name of at most 200 characters.");
            user.Name = name;
        }
        if (body.Locale is not null)
        {
            var language = await db.Languages.FirstOrDefaultAsync(l => l.Key == body.Locale && l.Active, ct)
                           ?? throw Problems.Of("unknown_key", "Unknown language.");
            // The key alone moves: the language row was read untracked, and handing it to the person
            // would ask EF Core to insert it, which the library door refuses.
            user.LocaleId = language.Id;
            locale = language.Key;
        }
        after["name"] = user.Name;
        after["locale"] = locale;
        if (membership is not null)
        {
            membership.NotificationPrefs = JsonSerializer.Serialize(prefs, JsonOptions.Api);
            after["notificationPrefs"] = prefs;
        }
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("user.updated", "user", user.Id, user.Name, "Profile updated.", before, after), ct);
        return await Read(ct);
    }

    /// <summary>
    /// Moves the "seen the library" bookmark to now (PRO-03). A visit within
    /// VISIT_MIN_INTERVAL_SECONDS of the last writes nothing, sparing the audit and outbox rows.
    /// </summary>
    public async Task MarkVisit(CancellationToken ct)
    {
        var uid = caller.RequireUserId();
        var membership = await db.Memberships.AsTracking().Include(m => m.User)
            .FirstOrDefaultAsync(m => m.UserId == uid && m.DeactivatedAt == null, ct) ?? throw Problems.NotFound();
        var seenBefore = membership.LastVisitAt;
        var now = clock.GetUtcNow().UtcDateTime;
        if (seenBefore is { } seen && now - seen >= TimeSpan.Zero && now - seen < TimeSpan.FromSeconds(orgSettings.VisitMinIntervalSeconds)) return;
        membership.LastVisitAt = now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("member.visited", "membership", membership.Id, membership.User.Name, "Marked the library as seen.",
            Before: new { lastVisitAt = seenBefore }, After: new { lastVisitAt = now }), ct);
    }

    public Task<IReadOnlyList<SessionOut>> Sessions(CancellationToken ct) => sessions.Live(caller.RequireUserId(), ct);

    /// <summary>A person ends one of their own sessions; another person's is a 404.</summary>
    public async Task RevokeSession(Guid id, CancellationToken ct)
    {
        var uid = caller.RequireUserId();
        if (!await db.UserSessions.AnyAsync(s => s.Id == id && s.UserId == uid, ct)) throw Problems.NotFound();
        await sessions.Revoke(id, "revoked_by_user", ct);
    }

    public static MembershipNotificationPrefs Prefs(string stored)
    {
        try
        {
            return JsonSerializer.Deserialize<MembershipNotificationPrefs>(string.IsNullOrEmpty(stored) ? "{}" : stored, JsonOptions.Api)
                   ?? new MembershipNotificationPrefs();
        }
        catch (JsonException)
        {
            return new MembershipNotificationPrefs();
        }
    }
}

/// <summary>
/// Out of office with a delegate (TEN-04). Delegation grants nothing: the delegate must
/// already hold every approve permission the absent person holds, and four eyes still applies.
/// </summary>
public sealed class OutOfOfficeLogic(AppDb db, Caller caller, Auditor auditor, TimeProvider clock)
{
    public async Task<MeOutOfOffice> Get(CancellationToken ct)
    {
        var membership = await Own(false, ct);
        return Out(membership, await Today(ct));
    }

    public async Task<MeOutOfOffice> Set(MeOutOfOfficeBody body, CancellationToken ct)
    {
        if ((body.UntilDate is null) != (body.DelegateId is null))
            throw Problems.Invalid(body.UntilDate is null ? "untilDate" : "delegateId", "both_or_neither",
                "Give both the last day you are away and your delegate, or neither to end your absence.");
        var today = await Today(ct);
        var membership = await Own(true, ct);
        var before = Snapshot(membership);
        string action, summary;
        if (body.UntilDate is not { } until)
        {
            membership.OutOfOfficeUntil = null;
            membership.DelegateId = null;
            membership.Delegate = null;
            (action, summary) = ("out_of_office.ended", $"{caller.Label} is back and no longer has a delegate.");
        }
        else
        {
            if (until < today) throw Problems.Invalid("untilDate", "past", "The last day you are away can't be in the past.");
            if (IsOpen(membership, today))
                throw new ProblemException(409, "already_delegated", "You are already away with a delegate. End that absence before you set another.");
            var delegateUser = await Delegate(body.DelegateId!.Value, membership, ct);
            membership.OutOfOfficeUntil = until;
            membership.DelegateId = delegateUser.Id;
            membership.Delegate = delegateUser;
            (action, summary) = ("out_of_office.set", $"{caller.Label} is away until {until:yyyy-MM-dd} with {delegateUser.Name} as delegate.");
        }
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(action, "membership", membership.Id, membership.User.Name, summary, before, Snapshot(membership)), ct);
        return Out(membership, today);
    }

    private async Task<Data.Entities.AppUser> Delegate(Guid delegateId, Data.Entities.Membership absent, CancellationToken ct)
    {
        var candidate = await db.Memberships.Include(m => m.User)
            .FirstOrDefaultAsync(m => m.UserId == delegateId && m.UserId != absent.UserId && m.DeactivatedAt == null && m.User.Status == "active", ct)
            ?? throw Problems.Invalid("delegateId", "unknown_member", "Choose another active member of your organisation as your delegate.");
        var missing = (await ApprovePermissions(absent.Id, ct)).Except(await ApprovePermissions(candidate.Id, ct));
        if (missing.Any())
            throw new ProblemException(422, "delegate_cannot_approve",
                $"{candidate.User.Name} can't approve everything you can. Choose someone whose role lets them approve it.")
            {
                Errors = [new FieldError("delegateId", "delegate_cannot_approve", "This person can't approve what you approve.")],
            };
        return await db.AppUsers.AsTracking().SingleAsync(u => u.Id == candidate.UserId, ct);
    }

    private async Task<IReadOnlySet<string>> ApprovePermissions(Guid membershipId, CancellationToken ct)
    {
        var lists = await db.MembershipRoles.Where(mr => mr.MembershipId == membershipId).Select(mr => mr.Role.Permissions).ToListAsync(ct);
        return lists.SelectMany(p => p).Where(Permissions.Approve.Contains).ToHashSet(StringComparer.Ordinal);
    }

    private async Task<Data.Entities.Membership> Own(bool forUpdate, CancellationToken ct)
    {
        var uid = caller.RequireUserId();
        var query = forUpdate
            ? db.Memberships.FromSql($"SELECT * FROM membership WHERE user_id = {uid} FOR UPDATE").AsTracking()
            : db.Memberships.Where(m => m.UserId == uid);
        return await query.Include(m => m.Delegate).Include(m => m.User).SingleOrDefaultAsync(ct) ?? throw Problems.NotFound();
    }

    private async Task<DateOnly> Today(CancellationToken ct) => OrganisationClock.Today(await db.Organisations.Select(o => o.Timezone).SingleAsync(ct), clock);

    private static bool IsOpen(Data.Entities.Membership m, DateOnly today) => m.OutOfOfficeUntil is { } until && until >= today;

    private static object Snapshot(Data.Entities.Membership m) => new { untilDate = m.OutOfOfficeUntil, delegateId = m.DelegateId };

    private static MeOutOfOffice Out(Data.Entities.Membership m, DateOnly today) => new(
        m.OutOfOfficeUntil, m.Delegate is null ? null : new NamedRef(m.Delegate.Id, m.Delegate.Name), IsOpen(m, today) && m.Delegate is not null);
}

public static class OrganisationClock
{
    /// <summary>Today on the organisation's calendar.</summary>
    public static DateOnly Today(string timezone, TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(timezone)).DateTime);
}

public sealed class MeModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddScoped<MeLogic>();
        services.AddScoped<SessionLogic>();
        services.AddScoped<OutOfOfficeLogic>();
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var me = api.MapGroup("/me");

        me.MapGet("", (MeLogic logic, CancellationToken ct) => logic.Read(ct))
            .RequirePerson()
            .WithTags("Identity")
            .WithName("getMe")
            .WithSummary("Read who you are and what you may do")
            .WithDescription("The first call every screen makes after sign-in: the signed-in person, the organisation, their roles and the permissions those roles grant, whether a step-up is fresh, the counts behind Today's decide-now panel, their notification switches and the departments they head. It changes nothing. Errors: `unauthenticated` (401) without a signed-in session.");

        me.MapPatch("", (MePatch body, MeLogic logic, CancellationToken ct) => logic.Update(body, ct))
            .RequirePerson()
            .WithTags("Identity")
            .WithName("updateMe")
            .WithSummary("Change your name, reading language or notification switches")
            .WithDescription("Changes the caller's own profile and records one audit event with the values before and after. Entra ID sets the name again at the next sign-in. Errors: `name_required` (422) for an empty name; `unknown_key` (422) for a language that is not active or a notification switch that does not exist; `not_found` (404) for switches of a person without a membership.");

        me.MapPost("/visit", async (MeLogic logic, CancellationToken ct) =>
            {
                await logic.MarkVisit(ct);
                return TypedResults.NoContent();
            })
            .RequirePerson()
            .WithTags("Identity")
            .WithName("markVisit")
            .WithSummary("Mark the library as seen, so what is new is new to you")
            .WithDescription("Moves the caller's bookmark to now. A second call within VISIT_MIN_INTERVAL_SECONDS (60 by default) writes nothing. Answers 204. Errors: `not_found` (404) for a person without a membership.");

        me.MapGet("/sessions", (MeLogic logic, CancellationToken ct) => logic.Sessions(ct))
            .RequirePerson()
            .WithTags("Identity")
            .WithName("listMySessions")
            .WithSummary("See where you are signed in")
            .WithDescription("The caller's own live browser sessions, the most recently used first, the one making the request marked current. It changes nothing.");

        me.MapDelete("/sessions/{sessionId:guid}", async (Guid sessionId, MeLogic logic, CancellationToken ct) =>
            {
                await logic.RevokeSession(sessionId, ct);
                return TypedResults.NoContent();
            })
            .RequirePerson()
            .WithTags("Identity")
            .WithName("revokeMySession")
            .WithSummary("Sign out one of your devices")
            .WithDescription("Ends one of the caller's own sessions with a security log entry and an audit event; the next request from it answers 401. Answers 204. Errors: `not_found` (404) for a session that is not the caller's.");

        me.MapGet("/out-of-office", (OutOfOfficeLogic logic, CancellationToken ct) => logic.Get(ct))
            .RequirePerson()
            .WithTags("Tenants")
            .WithName("getMyOutOfOffice")
            .WithSummary("Read your own absence and delegate")
            .WithDescription("The caller's last day away, their delegate and whether they are away today. It changes nothing. Errors: `not_found` (404) for a person without a membership.");

        me.MapPut("/out-of-office", (MeOutOfOfficeBody body, OutOfOfficeLogic logic, CancellationToken ct) => logic.Set(body, ct))
            .RequirePerson()
            .WithTags("Tenants")
            .WithName("putMyOutOfOffice")
            .WithSummary("Go out of office with a delegate, or come back early")
            .WithDescription("Sets the last day away and a delegate who receives the caller's notices meanwhile, or ends the absence when both are null. Delegation grants nothing. Errors: `validation_error` (422) for only one of the two, a past day or a delegate who is not another active member; `delegate_cannot_approve` (422) when the delegate cannot approve everything the caller can; `already_delegated` (409) while an absence is open.");
    }
}
