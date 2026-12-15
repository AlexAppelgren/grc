using ComplianceWatch.Modules.Me;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using P = ComplianceWatch.Platform.Auth.Permissions;

namespace ComplianceWatch.Modules.Governance;

public sealed class GovernanceModule : IModule
{
    private const string ReachWhat = "Tenant reach decides whether the organisation's own register decisions may reach the agents it runs itself. It is off until two different people holding `security.manage` switch it on: one requests it, the other approves it, each with a fresh step-up.";
    private const string ReachErrors = "`step_up_required` (403) without a fresh step-up; `permission_denied` (403) without `security.manage`; `unauthenticated` (401) without a session";

    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => GovernanceSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<GovernanceLogic>();
        services.AddScoped<ReachLogic>();
        services.AddScoped<SystemHealthLogic>();
        services.AddScoped<IMeCounter, TenantReachCounter>();
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        // The fence and access log of every agent access credential's call, whichever module answers it.
        api.AddEndpointFilter(AccessLog.Filter);

        api.MapGet("/audit-events", (string? subjectType, Guid? subjectId, Guid? actorId, DateTimeOffset? from, DateTimeOffset? to, int? limit, int? offset,
                GovernanceLogic logic, Settings settings, CancellationToken ct) =>
                logic.AuditEvents(subjectType, subjectId, actorId, from, to, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(P.AuditRead)
            .WithTags("Governance")
            .WithName("listAuditEvents")
            .WithSummary("See who changed what in the bank, when, and what it looked like before and after")
            .WithDescription("Every audit event, newest first, filtered by subject type, subject id, actor, and a time window (`from` inclusive, `to` exclusive). Each row names the actor, the action, the record, the values before and after, and whether a fresh step-up confirmed it. It changes nothing. Errors: `permission_denied` (403) without `audit.read`; `validation_error` (422) for a filter or page out of range.");

        api.MapGet("/ai-generations", (string? purpose, string? status, Guid? subjectId, int? limit, int? offset,
                GovernanceLogic logic, Settings settings, CancellationToken ct) =>
                logic.AiGenerations(purpose, status, subjectId, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(P.AiLogRead)
            .WithTags("Governance")
            .WithName("listAiGenerations")
            .WithSummary("See what a model wrote, which model wrote it and whether anybody has stood behind it")
            .WithDescription("Every logged model call, newest first: purpose, model and version, prompt template and hash (never the prompt), the output, its citations, tokens and its review. A library \"So what?\" reads confirmed or edited once the organisation's case confirmed it, and draft otherwise. It changes nothing. Errors: `permission_denied` (403) without `ai_log.read`; `validation_error` (422) for a filter or page out of range.");

        MapProblemReports(api);
        MapReach(api);
        SystemHealthLogic.Map(api);

        api.MapGet("/agent-access/{entryId:guid}/calls", (Guid entryId, int? limit, int? offset, GovernanceLogic logic, Settings settings, CancellationToken ct) =>
                logic.Calls(entryId, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(P.AgentAccessManage)
            .WithTags("Governance")
            .WithName("listAgentAccessCalls")
            .WithSummary("See every call an agent your bank runs itself has made")
            .WithDescription("The entry's access log, newest first: the credential, the operation, the filters (a value only when it is a key, never typed text), how many records it answered, the scope it was answered in, the duration and the status. Refused calls are logged too. It changes nothing. Errors: `not_found` (404) for an entry that does not exist; `permission_denied` (403) without `agent_access.manage`.");
    }

    private static void MapProblemReports(RouteGroupBuilder api)
    {
        api.MapPost("/problem-reports", async (ProblemReportBody body, GovernanceLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Report(body, ct)))
            .RequirePermission(P.ProblemsReport)
            .WithTags("Governance")
            .WithName("reportProblem")
            .WithSummary("Tell your colleagues that something in the library looks wrong")
            .WithDescription("Files a report on an obligation or an instrument; nobody edits the library from here. Answers 201. The audit event names the record and the version, never the text. Errors: `not_found` (404) for a record that does not exist; `description_required` (422) for an empty description; `invalid_value` (422) for a version below 1; `unknown_key` (422) for a language that is not active; `rate_limited` (429) past PROBLEM_REPORTS_PER_USER_PER_HOUR an hour; `permission_denied` (403) without `problems.report`.");

        api.MapGet("/problem-reports", (string? status, string? subjectType, Guid? subjectId, int? limit, int? offset,
                GovernanceLogic logic, Settings settings, CancellationToken ct) =>
                logic.Reports(status, subjectType, subjectId, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(P.ProblemsReport)
            .WithTags("Governance")
            .WithName("listProblemReports")
            .WithSummary("See what your colleagues reported as looking wrong in the library, and how each report was closed")
            .WithDescription("Newest first. A member holding `proposals.create` reads every report; everyone else reads only their own. It changes nothing. Errors: `permission_denied` (403) without `problems.report`.");

        api.MapPatch("/problem-reports/{reportId:guid}", (Guid reportId, ProblemReportClose body, GovernanceLogic logic, CancellationToken ct) =>
                logic.Close(reportId, body, ct))
            .RequirePermission(P.ProblemsReport)
            .WithTags("Governance")
            .WithName("closeProblemReport")
            .WithSummary("Close a problem report with a note saying what you found")
            .WithDescription("Closes an open report as answered, fixed or rejected, with a note for the reporter. The reporter or a holder of `proposals.create` may close it. The audit event names the status, never the note. Errors: `not_found` (404); `permission_denied` (403, with `requiredPermission` proposals.create) for anyone else; `already_closed` (409); `note_required` (422) for an empty note; `rate_limited` (429) past PROBLEM_REPORTS_PER_USER_PER_HOUR closes an hour.");
    }

    private static void MapReach(RouteGroupBuilder api)
    {
        var reach = api.MapGroup("/tenant/reach");

        reach.MapGet("", (ReachLogic logic, CancellationToken ct) => logic.View(ct))
            .RequirePermission(P.SecurityManage)
            .WithTags("Governance")
            .WithName("getTenantReach")
            .WithSummary("See whether our register may reach the agents we run ourselves")
            .WithDescription($"{ReachWhat} Answers whether reach is on, who last switched it and when, and the request waiting for a second person. It changes nothing. Errors: `permission_denied` (403) without `security.manage`.");

        reach.MapPost("/requests", async (ReachLogic logic, CancellationToken ct) => TypedResults.Created((string?)null, await logic.Request(ct)))
            .RequirePermission(P.SecurityManage)
            .RequireStepUp()
            .WithTags("Governance")
            .WithName("requestTenantReach")
            .WithSummary("Ask for our register to reach the agents we run ourselves")
            .WithDescription($"{ReachWhat} Makes the request a second person decides; nothing reaches any agent yet. Answers 201 with the request. Audited as `tenant_reach.requested`. Errors: `request_pending` (409) when a request is already waiting; `invalid_transition` (409) when reach is already on; {ReachErrors}.");

        reach.MapPost("/requests/{requestId}/approve", (string requestId, HttpContext http, ReachLogic logic, CancellationToken ct) =>
                logic.Approve(requestId, OptionalIfMatch(http), ct))
            .RequirePermission(P.SecurityManage)
            .RequireStepUp()
            .WithTags("Governance")
            .WithName("approveTenantReach")
            .WithSummary("Approve tenant reach as the second person")
            .WithDescription($"{ReachWhat} Approves a pending request: reach is on at once. Takes no body; send `If-Match` with the version last read to be told when someone decided first. Audited as `tenant_reach.approved`. Errors: `not_found` (404) for a request that does not exist; `invalid_transition` (409) for a request already decided; `four_eyes_violation` (409) for the person who asked; `stale_write` (409) for an old `If-Match`; `validation_error` (422) for an `If-Match` that is not a version; {ReachErrors}.");

        reach.MapPost("/requests/{requestId}/reject", (string requestId, HttpContext http, ReachLogic logic, CancellationToken ct) =>
                logic.Reject(requestId, OptionalIfMatch(http), ct))
            .RequirePermission(P.SecurityManage)
            .RequireStepUp()
            .WithTags("Governance")
            .WithName("rejectTenantReach")
            .WithSummary("Turn down a request for tenant reach")
            .WithDescription($"{ReachWhat} Rejects a pending request: reach stays off and the request is final. Takes no body; send `If-Match` with the version last read. Audited as `tenant_reach.rejected`. Errors: `not_found` (404); `invalid_transition` (409) for a request already decided; `four_eyes_violation` (409) for the person who asked; `stale_write` (409) for an old `If-Match`; `validation_error` (422) for an `If-Match` that is not a version; {ReachErrors}.");

        reach.MapPost("/off", (ReachLogic logic, CancellationToken ct) => logic.SwitchOff(ct))
            .RequirePermission(P.SecurityManage)
            .RequireStepUp()
            .WithTags("Governance")
            .WithName("switchOffTenantReach")
            .WithSummary("Switch tenant reach off for every agent at once")
            .WithDescription($"{ReachWhat} Switches reach off from the next read for every agent access entry, whatever each entry's own setting says. One person is enough. Answers the reach state. Audited as `tenant_reach.switched_off`. Errors: `invalid_transition` (409) when reach is already off; {ReachErrors}.");
    }

    /// <summary>If-Match is optional on a reach decision: absent means no check, present and not a version is a 422.</summary>
    internal static int? OptionalIfMatch(HttpContext http) =>
        string.IsNullOrWhiteSpace(http.Request.Headers.IfMatch.ToString()) ? null : IfMatch.Required(http);
}
