using System.ComponentModel;
using System.Globalization;
using ComplianceWatch.Data;
using ComplianceWatch.Platform.Auth;
using Microsoft.EntityFrameworkCore;
using P = ComplianceWatch.Platform.Auth.Permissions;

namespace ComplianceWatch.Modules.Organisation;

[Description("A vocabulary row as the API names it: its stable key, its kind, and its label in the reader's language.")]
public sealed record VocabRef(
    [property: Description("The row's stable key, which never changes.")] string Key,
    [property: Description("The row's kind, a fixed word the product branches on, or null when the list has no kinds.")] string? Kind,
    [property: Description("The label in the reader's language: their own, then the organisation's default, then English, then the original.")] string Label);

/// <summary>
/// Labels are rows in many languages (VOC-01). The reader's order is their own language, then
/// the organisation's default language, then English; a row without any of those falls back to
/// its original label, then any label, then its key, so an unlabelled row still renders.
/// </summary>
/// <summary>Role queries the array column needs in SQL: the permissions column is a text array EF reads but cannot search.</summary>
public static class RoleQueries
{
    /// <summary>The ids of the active roles that grant <paramref name="permission"/>, as a subquery.</summary>
    public static IQueryable<Guid> Granting(AppDb db, string permission) =>
        db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM tenant_role WHERE active AND {permission} = ANY(permissions)");
}

public static class Labels
{
    public const string DefaultLanguage = "en";

    public static async Task<IReadOnlyList<string>> Order(AppDb db, Guid? userId, CancellationToken ct)
    {
        var order = new List<string>(3);
        if (userId is { } uid
            && await db.AppUsers.Where(u => u.Id == uid && u.Locale != null).Select(u => u.Locale!.Key).FirstOrDefaultAsync(ct) is { } own)
            order.Add(own);
        if (await db.Organisations.Where(o => o.DefaultLanguage != null).Select(o => o.DefaultLanguage!.Key).FirstOrDefaultAsync(ct) is { } org)
            order.Add(org);
        order.Add(DefaultLanguage);
        return order;
    }

    public static string Of(IEnumerable<(string Language, string Text, bool IsOriginal)> labels, IReadOnlyList<string> order, string key)
    {
        var rows = labels.Where(l => l.Text.Length > 0).ToList();
        foreach (var language in order)
            if (rows.FirstOrDefault(l => l.Language == language) is { Text: { } text } && text.Length > 0) return text;
        return rows.FirstOrDefault(l => l.IsOriginal).Text ?? rows.FirstOrDefault().Text ?? key;
    }
}

/// <summary>Reads a bounded integer setting the way Django's env_int did: a value outside its bounds stops the boot.</summary>
public static class Env
{
    public static int Int(IConfiguration config, string key, int fallback, int min, int max)
    {
        if (config[key] is not { Length: > 0 } raw) return fallback;
        var value = int.Parse(raw, CultureInfo.InvariantCulture);
        if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
        return value;
    }
}

/// <summary>The Django settings the organisation pages read, same names, defaults and bounds.</summary>
public sealed record OrganisationSettings(
    int SessionIdleMinutesMin, int SessionIdleMinutesMax, int SessionAbsoluteHoursMax,
    int VisitMinIntervalSeconds,
    IReadOnlyList<int> ReminderDaysBefore, IReadOnlyList<int> ReviewReminderDaysBefore, int EscalateAfterDays,
    string EscalateToRole, string DigestWeekday, int TriageTargetHours)
{
    public static readonly IReadOnlyList<string> Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    public static OrganisationSettings Load(IConfiguration config)
    {
        var idleMax = Env.Int(config, "SESSION_IDLE_MINUTES_MAX", 8 * 60, 1, 1440);
        static IReadOnlyList<int> Days(string? raw, string fallback) =>
            (raw is { Length: > 0 } ? raw : fallback).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToList();
        var weekday = config["WORKFLOW_DIGEST_WEEKDAY"] is { Length: > 0 } w ? w : "monday";
        if (!Weekdays.Contains(weekday)) throw new InvalidOperationException($"WORKFLOW_DIGEST_WEEKDAY={weekday} is not a weekday");
        return new OrganisationSettings(
            Env.Int(config, "SESSION_IDLE_MINUTES_MIN", 15, 1, idleMax),
            idleMax,
            Env.Int(config, "SESSION_ABSOLUTE_HOURS_MAX", 24, 1, 168),
            Env.Int(config, "VISIT_MIN_INTERVAL_SECONDS", 60, 1, 86_400),
            Days(config["WORKFLOW_REMINDER_DAYS_BEFORE"], "3"),
            Days(config["WORKFLOW_REVIEW_REMINDER_DAYS_BEFORE"], "30"),
            Env.Int(config, "WORKFLOW_ESCALATE_AFTER_DAYS", 5, 1, 90),
            config["WORKFLOW_ESCALATE_TO_ROLE"] is { Length: > 0 } r ? r : "compliance_officer",
            weekday,
            Env.Int(config, "WORKFLOW_TRIAGE_TARGET_HOURS", 48, 1, 720));
    }
}

/// <summary>
/// The permissions a role of the organisation can grant, with what each lets a person do
/// (PRD section 6 as the SEB edition amends it). The library team's permissions are not
/// listed: their roles come from Entra ID and are never composed here.
/// </summary>
public static class PermissionCatalog
{
    public static readonly IReadOnlyDictionary<string, string> Descriptions = new SortedDictionary<string, string>(StringComparer.Ordinal)
    {
        [P.LibraryRead] = "Read the shared library of instruments, provisions and obligations.",
        [P.WatchRead] = "Read the watch feed of regulatory changes.",
        [P.RoadmapRead] = "Read the roadmap of dated changes.",
        [P.SearchUse] = "Search and ask questions of the library.",
        [P.CommentsWrite] = "Write comments on cases and records.",
        [P.ProblemsReport] = "Report a problem with a library record.",
        [P.RegisterRead] = "Read the obligation register and its statuses.",
        [P.CasesRead] = "Read change cases.",
        [P.ReportsRead] = "Read reports.",
        [P.AuditRead] = "Read the audit log.",
        [P.FootprintRequest] = "Request a change to the regulatory scope.",
        [P.FootprintApprove] = "Approve a change to the regulatory scope requested by someone else.",
        [P.CasesTriage] = "Triage new cases: urgency and owner.",
        [P.CasesWork] = "Work a case: so what, assessment, actions, evidence, request sign-off.",
        [P.CasesContribute] = "Contribute to a case: assessment input, actions, evidence.",
        [P.CasesSignoff] = "Sign off a case worked by someone else.",
        [P.RegisterEdit] = "Edit register entries.",
        [P.GapsEdit] = "Edit gaps.",
        [P.ApplicabilityApprove] = "Set whether an obligation applies, after confirming it.",
        [P.RiskAcceptApprove] = "Approve a risk acceptance requested by someone else.",
        [P.ProposalsCreate] = "Propose a change to the shared library.",
        [P.PrivateRecordsApprove] = "Approve or reject a proposal of the organisation's own records, filed by someone else.",
        [P.ExportsCreate] = "Create exports.",
        [P.AiLogRead] = "Read the AI generation log.",
        [P.MembersManage] = "Change members' custom roles, teams and titles, remove members and end their sessions.",
        [P.RolesManage] = "Create and change the organisation's roles.",
        [P.SecurityManage] = "Change the security policy, read the security log and decide on agents' reach into the register.",
        [P.VocabManage] = "Manage the organisation's vocabularies.",
        [P.WorkflowManage] = "Manage workflow policy.",
        [P.AgentsManage] = "Switch agents on and off and set their cadence and budget.",
        [P.IntegrationsManage] = "Manage integrations.",
        [P.AgentAccessManage] = "Register, change and revoke the agents the organisation runs itself and set their reach.",
        [P.FeedbackCreate] = "Send feedback to the product team.",
        [P.FeedbackManage] = "Triage everyone's feedback and answer it.",
    };

    public static bool IsTenantPermission(string key) => Descriptions.ContainsKey(key);
}

public static class OrgUnitKinds
{
    /// <summary>A department is a business area, business unit or function; a group or a legal entity never is.</summary>
    public static readonly string[] Departments = ["business_area", "business_unit", "function"];
    public static readonly string[] All = ["group", "legal_entity", "business_area", "business_unit", "function"];
}
