using System.ComponentModel;
using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Organisation;

[Description("The organisation's profile, AI switch, workflow policy and setup progress.")]
public sealed record TenantOut(
    [property: Description("The organisation's id.")] Guid Id,
    [property: Description("Its name.")] string Name,
    [property: Description("A short lowercase name made from the name, for example seb.")] string Slug,
    [property: Description("Its IANA timezone, for example Europe/Stockholm.")] string Timezone,
    [property: Description("Always active: the one organisation of this deployment.")] string Status,
    [property: Description("The language its content is read in when a person chose none, or null.")] VocabRef? DefaultLanguage,
    [property: Description("The languages its own content is written in, in order.")] IReadOnlyList<VocabRef> ContentLanguages,
    [property: Description("Whether AI features may call a model for it.")] bool AiEnabled,
    [property: Description("The workflow policy in force.")] TenantWorkflow Workflow,
    [property: Description("The platform's defaults, to compare with and reset to.")] TenantWorkflow WorkflowDefaults,
    [property: Description("How far setup has come.")] Onboarding Onboarding);

[Description("The workflow policy: reminders, escalation, the digest day and the triage target.")]
public sealed record TenantWorkflow(
    [property: Description("Days before a due date that reminders go out, largest first.")] IReadOnlyList<int> ReminderDaysBefore,
    [property: Description("Days before a review date that reminders go out, largest first.")] IReadOnlyList<int> ReviewReminderDaysBefore,
    [property: Description("Days overdue after which work escalates, 1 to 90.")] int EscalateAfterDays,
    [property: Description("The role work escalates to.")] VocabRef EscalateToRole,
    [property: Description("The weekday the digest goes out: monday to sunday.")] string DigestWeekday,
    [property: Description("Hours within which a new case should be triaged, 1 to 720.")] int TriageTargetHours);

[Description("Setup progress: the steps and how many are done.")]
public sealed record Onboarding(
    [property: Description("How many steps are done.")] int StepsDone,
    [property: Description("The steps in order: profile (a name, a default language and a content language are set), members (a second person has been added), footprint (the regulatory scope holds a term) and vocabularies (a person has changed one of the organisation's lists).")] IReadOnlyList<OnboardingStep> Steps);

[Description("One setup step.")]
public sealed record OnboardingStep(
    [property: Description("The step's key: profile, members, footprint or vocabularies.")] string Key,
    [property: Description("Whether it is done.")] bool Done);

[Description("Changes to the organisation's profile. A field left out or null keeps its value.")]
public sealed record TenantPatch(
    [property: Description("Its name, 1 to 200 characters.")] string? Name = null,
    [property: Description("An IANA timezone, at most 64 characters, for example Europe/Stockholm.")] string? Timezone = null,
    [property: Description("The key of an active language, at most 8 characters.")] string? DefaultLanguage = null,
    [property: Description("The keys of active languages its content is written in, at least one, in order.")] IReadOnlyList<string>? ContentLanguages = null);

[Description("The organisation's AI switch.")]
public sealed record TenantAiBody([property: Description("Whether AI features may call a model.")] bool Enabled);

[Description("Changes to the workflow policy. A field left out or null keeps its value.")]
public sealed record TenantWorkflowPatch(
    [property: Description("1 to 5 lead days, each 1 to 90.")] IReadOnlyList<int>? ReminderDaysBefore = null,
    [property: Description("1 to 5 lead days, each 1 to 90.")] IReadOnlyList<int>? ReviewReminderDaysBefore = null,
    [property: Description("1 to 90 days.")] int? EscalateAfterDays = null,
    [property: Description("The key of an active role, at most 80 characters.")] string? EscalateToRole = null,
    [property: Description("monday, tuesday, wednesday, thursday, friday, saturday or sunday.")] string? DigestWeekday = null,
    [property: Description("1 to 720 hours.")] int? TriageTargetHours = null);

[Description("The session limits: the organisation's own, or null for the platform default, and the bounds.")]
public sealed record SecurityPolicyOut(
    [property: Description("Minutes without use after which a session ends, or null for the default.")] int? SessionIdleMinutes,
    [property: Description("Hours after which a session always ends, or null for the default.")] int? SessionAbsoluteHours,
    [property: Description("The platform's idle limit in minutes.")] int SessionIdleMinutesDefault,
    [property: Description("The largest idle limit allowed, SESSION_IDLE_MINUTES_MAX.")] int SessionIdleMinutesMax,
    [property: Description("The platform's session limit in hours.")] int SessionAbsoluteHoursDefault,
    [property: Description("The largest session limit allowed, SESSION_ABSOLUTE_HOURS_MAX.")] int SessionAbsoluteHoursMax,
    [property: Description("When the policy was last changed, or null.")] DateTime? UpdatedAt,
    [property: Description("Who changed it last, or null.")] NamedRef? UpdatedBy);

[Description("New session limits. Null means the platform default.")]
public sealed record SecurityPolicyBody(
    [property: Description("Minutes, at least SESSION_IDLE_MINUTES_MIN (15) and at most SESSION_IDLE_MINUTES_MAX, or null.")] int? SessionIdleMinutes,
    [property: Description("Hours, at least 1 and at most SESSION_ABSOLUTE_HOURS_MAX, or null.")] int? SessionAbsoluteHours);

/// <summary>
/// The organisation's profile, AI switch and workflow policy (TEN-01, D-07, COL-02) and its
/// session policy (ID-08, ADM-01). Every write locks the organisation row and records one
/// audit event with the values before and after.
/// </summary>
public sealed partial class TenantLogic(AppDb db, Caller caller, Auditor auditor, Settings settings, OrganisationSettings orgSettings, TimeProvider clock)
{
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlug();

    public async Task<TenantOut> Read(CancellationToken ct)
    {
        var org = await db.Organisations.Include(o => o.DefaultLanguage).SingleAsync(ct);
        var languages = await ContentLanguageRefs(ct);
        var order = await Labels.Order(db, caller.UserId, ct);
        var profileDone = org.Name.Trim().Length > 0 && org.DefaultLanguageId is not null && languages.Count > 0;
        var steps = new List<OnboardingStep>
        {
            new("profile", profileDone),
            new("members", await db.Memberships.CountAsync(ct) > 1),
            new("footprint", await db.FootprintTerms.AnyAsync(ct)),
            // Reviewed when a person has changed one of the organisation's lists: the audit log is the only record of that.
            new("vocabularies", await db.AuditEvents.AnyAsync(a => a.SubjectType == "vocabulary" && a.ActorType == "user", ct)),
        };
        return new TenantOut(org.Id, org.Name, NotSlug().Replace(org.Name.ToLowerInvariant(), "-").Trim('-'), org.Timezone, "active",
            org.DefaultLanguage is null ? null : new VocabRef(org.DefaultLanguage.Key, null, org.DefaultLanguage.Name),
            languages, org.AiEnabled,
            new TenantWorkflow(org.ReminderDaysBefore.Select(d => (int)d).ToList(), org.ReviewReminderDaysBefore.Select(d => (int)d).ToList(),
                org.EscalateAfterDays, await RoleRef(org.EscalateToRole, order, ct), org.DigestWeekday, org.TriageTargetHours),
            new TenantWorkflow(orgSettings.ReminderDaysBefore, orgSettings.ReviewReminderDaysBefore, orgSettings.EscalateAfterDays,
                await RoleRef(orgSettings.EscalateToRole, order, ct), orgSettings.DigestWeekday, orgSettings.TriageTargetHours),
            new Onboarding(steps.Count(s => s.Done), steps));
    }

    public async Task<TenantOut> Update(TenantPatch body, CancellationToken ct)
    {
        var org = await Locked(ct);
        var before = await Profile(org, ct);
        if (body.Name is not null)
        {
            var name = body.Name.Trim();
            if (name.Length == 0) throw Problems.Of("name_required", "Give the organisation a name.");
            if (name.Length > 200) throw Problems.Invalid("name", "length", "Give a name of at most 200 characters.");
            org.Name = name;
        }
        if (body.Timezone is not null)
        {
            var zone = body.Timezone.Trim();
            if (zone.Length is 0 or > 64 || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
                throw Problems.Of("unknown_key", "Unknown timezone.");
            org.Timezone = zone;
        }
        if (body.DefaultLanguage is not null) org.DefaultLanguageId = (await Languages([body.DefaultLanguage], ct))[0].Id;
        await db.SaveChangesAsync(ct);
        if (body.ContentLanguages is not null)
        {
            var languages = await Languages(body.ContentLanguages, ct);
            await db.ContentLanguages.ExecuteDeleteAsync(ct);
            db.ContentLanguages.AddRange(languages.Select((l, i) => new ContentLanguage { Id = Guid.CreateVersion7(), LanguageId = l.Id, SortOrder = i }));
            await db.SaveChangesAsync(ct);
        }
        await auditor.Record(new AuditEntry("tenant.updated", "tenant", org.Id, org.Name, "Organisation profile updated.",
            before, await Profile(org, ct)), ct);
        return await Read(ct);
    }

    /// <summary>The organisation's own AI switch (D-07): a security change, stepped up and audited.</summary>
    public async Task<TenantOut> SetAi(bool enabled, CancellationToken ct)
    {
        var org = await Locked(ct);
        var before = new { aiEnabled = org.AiEnabled };
        org.AiEnabled = enabled;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("tenant.ai_switched", "tenant", org.Id, org.Name,
            enabled ? "AI features switched on." : "AI features switched off.", before, new { aiEnabled = enabled }), ct);
        return await Read(ct);
    }

    public async Task<TenantOut> UpdateWorkflow(TenantWorkflowPatch body, CancellationToken ct)
    {
        CheckDays("reminderDaysBefore", body.ReminderDaysBefore);
        CheckDays("reviewReminderDaysBefore", body.ReviewReminderDaysBefore);
        if (body.EscalateAfterDays is < 1 or > 90) throw Problems.Invalid("escalateAfterDays", "out_of_range", "Give 1 to 90 days.");
        if (body.TriageTargetHours is < 1 or > 720) throw Problems.Invalid("triageTargetHours", "out_of_range", "Give 1 to 720 hours.");
        var org = await Locked(ct);
        var before = Workflow(org);
        if (body.EscalateToRole is not null)
        {
            var key = body.EscalateToRole.Trim().ToLowerInvariant();
            if (!await db.TenantRoles.AnyAsync(r => r.Key == key && r.Active, ct))
                throw UnknownKey("escalateToRole", "Pick one of your organisation's roles.");
            org.EscalateToRole = key;
        }
        if (body.DigestWeekday is not null)
        {
            if (!OrganisationSettings.Weekdays.Contains(body.DigestWeekday)) throw UnknownKey("digestWeekday", "Pick a day of the week.");
            org.DigestWeekday = body.DigestWeekday;
        }
        if (body.ReminderDaysBefore is not null) org.ReminderDaysBefore = LeadDays(body.ReminderDaysBefore);
        if (body.ReviewReminderDaysBefore is not null) org.ReviewReminderDaysBefore = LeadDays(body.ReviewReminderDaysBefore);
        if (body.EscalateAfterDays is { } days) org.EscalateAfterDays = (short)days;
        if (body.TriageTargetHours is { } hours) org.TriageTargetHours = (short)hours;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("tenant.workflow_updated", "tenant", org.Id, org.Name, "Workflow policy updated.", before, Workflow(org)), ct);
        return await Read(ct);
    }

    public async Task<SecurityPolicyOut> ReadPolicy(CancellationToken ct)
    {
        var policy = await db.SecurityPolicies.Include(p => p.UpdatedBy).OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        return new SecurityPolicyOut(policy?.SessionIdleMinutes, policy?.SessionAbsoluteHours,
            settings.SessionIdleMinutes, orgSettings.SessionIdleMinutesMax, settings.SessionAbsoluteHours, orgSettings.SessionAbsoluteHoursMax,
            policy?.UpdatedAt, policy?.UpdatedBy is { } by ? new NamedRef(by.Id, by.Name) : null);
    }

    /// <summary>
    /// Replaces the session limits (null is the platform default), refusing either above its
    /// maximum. The holders of security.manage other than the changer are named in the outbox
    /// payload so they are told.
    /// </summary>
    public async Task<SecurityPolicyOut> PutPolicy(SecurityPolicyBody body, CancellationToken ct)
    {
        if (body.SessionIdleMinutes is { } idle && idle < orgSettings.SessionIdleMinutesMin)
            throw Problems.Invalid("sessionIdleMinutes", "below_minimum",
                $"The idle limit is at least {orgSettings.SessionIdleMinutesMin} minutes, longer than a sign-in stays fresh.");
        if (body.SessionAbsoluteHours is < 1) throw Problems.Invalid("sessionAbsoluteHours", "below_minimum", "The session limit is at least 1 hour.");
        var errors = new List<FieldError>();
        if (body.SessionIdleMinutes > orgSettings.SessionIdleMinutesMax)
            errors.Add(new("sessionIdleMinutes", "above_platform_maximum", $"The idle limit can be at most {orgSettings.SessionIdleMinutesMax} minutes."));
        if (body.SessionAbsoluteHours > orgSettings.SessionAbsoluteHoursMax)
            errors.Add(new("sessionAbsoluteHours", "above_platform_maximum", $"The session limit can be at most {orgSettings.SessionAbsoluteHoursMax} hours."));
        if (errors.Count > 0)
            throw new ProblemException(422, "above_platform_maximum", string.Join(" ", errors.Select(e => e.Detail))) { Errors = errors };
        var org = await Locked(ct);
        var policy = await db.SecurityPolicies.AsTracking().OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        var before = new { sessionIdleMinutes = policy?.SessionIdleMinutes, sessionAbsoluteHours = policy?.SessionAbsoluteHours };
        if (policy is null)
        {
            policy = new SecurityPolicy { Id = Guid.CreateVersion7(), CredentialPolicy = "any", AllowedAuthenticators = "[]" };
            db.SecurityPolicies.Add(policy);
        }
        policy.SessionIdleMinutes = body.SessionIdleMinutes;
        policy.SessionAbsoluteHours = body.SessionAbsoluteHours;
        policy.UpdatedById = caller.UserId;
        policy.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        var notify = await PeopleHolding(Permissions.SecurityManage, ct);
        await auditor.Record(new AuditEntry("security_policy.updated", "security_policy", org.Id, org.Name, "Session limits changed.",
            before, new { sessionIdleMinutes = policy.SessionIdleMinutes, sessionAbsoluteHours = policy.SessionAbsoluteHours },
            Payload: new { subjectId = org.Id.ToString(), notify = notify.Where(id => id != caller.UserId).Select(id => id.ToString()).Order(StringComparer.Ordinal) }), ct);
        return await ReadPolicy(ct);
    }

    /// <summary>The active members one of whose active roles grants <paramref name="permission"/>.</summary>
    private Task<List<Guid>> PeopleHolding(string permission, CancellationToken ct) =>
        db.Memberships.Where(m => m.DeactivatedAt == null && m.User.Status == "active"
                                  && m.MembershipRoles.Any(mr => RoleQueries.Granting(db, permission).Contains(mr.RoleId)))
            .Select(m => m.UserId).ToListAsync(ct);

    private async Task<Data.Entities.Organisation> Locked(CancellationToken ct) =>
        await db.Organisations.FromSql($"SELECT * FROM organisation FOR UPDATE").AsTracking().SingleAsync(ct);

    private async Task<object> Profile(Data.Entities.Organisation org, CancellationToken ct) => new
    {
        name = org.Name,
        timezone = org.Timezone,
        defaultLanguage = org.DefaultLanguageId is { } id ? await db.Languages.Where(l => l.Id == id).Select(l => l.Key).SingleAsync(ct) : null,
        contentLanguages = (await ContentLanguageRefs(ct)).Select(l => l.Key).ToList(),
    };

    private Task<List<VocabRef>> ContentLanguageRefs(CancellationToken ct) =>
        db.ContentLanguages.OrderBy(c => c.SortOrder).ThenBy(c => c.Id).Select(c => new VocabRef(c.Language.Key, null, c.Language.Name)).ToListAsync(ct);

    private async Task<List<Language>> Languages(IReadOnlyList<string> keys, CancellationToken ct)
    {
        var wanted = keys.Distinct(StringComparer.Ordinal).ToList();
        if (wanted.Count == 0) throw Problems.Of("languages_required", "Pick at least one content language.");
        var found = await db.Languages.Where(l => wanted.Contains(l.Key) && l.Active).ToListAsync(ct);
        var unknown = wanted.Where(k => found.All(l => l.Key != k)).ToList();
        if (unknown.Count > 0) throw Problems.Of("unknown_key", $"Unknown language: {string.Join(", ", unknown)}.");
        return wanted.Select(k => found.Single(l => l.Key == k)).ToList();
    }

    /// <summary>A retired role still reads with its label, so the policy says what it points at.</summary>
    private async Task<VocabRef> RoleRef(string key, IReadOnlyList<string> order, CancellationToken ct)
    {
        var role = await db.TenantRoles.Include(r => r.TenantRoleLabels).FirstOrDefaultAsync(r => r.Key == key, ct);
        return role is null ? new VocabRef(key, null, key) : MembersLogic.Ref(role, order);
    }

    private static object Workflow(Data.Entities.Organisation org) => new
    {
        reminderDaysBefore = org.ReminderDaysBefore,
        reviewReminderDaysBefore = org.ReviewReminderDaysBefore,
        escalateAfterDays = org.EscalateAfterDays,
        escalateToRole = org.EscalateToRole,
        digestWeekday = org.DigestWeekday,
        triageTargetHours = org.TriageTargetHours,
    };

    private static void CheckDays(string field, IReadOnlyList<int>? days)
    {
        if (days is not null && (days.Count is < 1 or > 5 || days.Any(d => d is < 1 or > 90)))
            throw Problems.Invalid(field, "out_of_range", "Give 1 to 5 lead days, each 1 to 90.");
    }

    private static List<short> LeadDays(IReadOnlyList<int> days) => days.Distinct().OrderDescending().Select(d => (short)d).ToList();

    private static ProblemException UnknownKey(string field, string detail) =>
        new(422, "unknown_key", detail) { Errors = [new FieldError(field, "unknown_key", detail)] };
}
