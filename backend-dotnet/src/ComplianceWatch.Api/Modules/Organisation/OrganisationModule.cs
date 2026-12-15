using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using P = ComplianceWatch.Platform.Auth.Permissions;

namespace ComplianceWatch.Modules.Organisation;

public sealed class OrganisationModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => OrganisationSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<TenantLogic>();
        services.AddScoped<MembersLogic>();
        services.AddScoped<RemovalLogic>();
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var tenant = api.MapGroup("/tenant");
        MapProfile(api, tenant);
        MapPeople(api, tenant);
    }

    private static void MapProfile(RouteGroupBuilder api, RouteGroupBuilder tenant)
    {
        tenant.MapGet("", (TenantLogic logic, CancellationToken ct) => logic.Read(ct))
            .RequirePerson()
            .WithTags("Tenants")
            .WithName("getTenant")
            .WithSummary("Read your organisation's profile")
            .WithDescription("The organisation's name, timezone, languages, AI switch, workflow policy with the platform defaults, and setup progress. Any signed-in member may read it. It changes nothing.");

        tenant.MapPatch("", (TenantPatch body, TenantLogic logic, CancellationToken ct) => logic.Update(body, ct))
            .RequirePermission(P.SecurityManage)
            .WithTags("Tenants")
            .WithName("updateTenant")
            .WithSummary("Change your organisation's name, timezone or languages")
            .WithDescription("Changes the profile with one audit event holding the values before and after. Errors: `name_required` (422) for an empty name; `unknown_key` (422) for an unknown timezone or a language that is not active; `languages_required` (422) for an empty list of content languages.");

        tenant.MapPut("/ai", (TenantAiBody body, TenantLogic logic, CancellationToken ct) => logic.SetAi(body.Enabled, ct))
            .RequirePermission(P.SecurityManage)
            .RequireStepUp()
            .WithTags("Tenants")
            .WithName("setTenantAi")
            .WithSummary("Switch AI features on or off for your organisation")
            .WithDescription("A security change: needs a fresh step-up and is audited with it. Every model call reads the switch first. Errors: `step_up_required` (403) without a fresh step-up.");

        tenant.MapPatch("/workflow", (TenantWorkflowPatch body, TenantLogic logic, CancellationToken ct) => logic.UpdateWorkflow(body, ct))
            .RequirePermission(P.WorkflowManage)
            .WithTags("Tenants")
            .WithName("updateTenantWorkflow")
            .WithSummary("Change reminders, escalation, the digest day and the triage target")
            .WithDescription("Lead days are stored unique and largest first. Errors: `unknown_key` (422) for a role that is not active or a day that is not a weekday; `validation_error` (422) for a number or list out of its range.");

        tenant.MapGet("/security-policy", (TenantLogic logic, CancellationToken ct) => logic.ReadPolicy(ct))
            .RequirePermission(P.SecurityManage)
            .WithTags("Tenants")
            .WithName("getSecurityPolicy")
            .WithSummary("Read the session limits")
            .WithDescription("The organisation's idle and absolute session limits, null for the platform default, with the defaults and the maximums. It changes nothing.");

        tenant.MapPut("/security-policy", (SecurityPolicyBody body, TenantLogic logic, CancellationToken ct) => logic.PutPolicy(body, ct))
            .RequirePermission(P.SecurityManage)
            .RequireStepUp()
            .WithTags("Tenants")
            .WithName("putSecurityPolicy")
            .WithSummary("Change the session limits")
            .WithDescription("Replaces both limits; null is the platform default. Sessions follow the new limits at their next request. The other holders of `security.manage` are told. Errors: `above_platform_maximum` (422) above SESSION_IDLE_MINUTES_MAX or SESSION_ABSOLUTE_HOURS_MAX; `validation_error` (422) below SESSION_IDLE_MINUTES_MIN; `step_up_required` (403) without a fresh step-up.");

        api.MapGet("/reference/permissions", () => MembersLogic.PermissionList())
            .RequirePerson()
            .WithTags("Identity")
            .WithName("listPermissions")
            .WithSummary("List the permissions a role can grant")
            .WithDescription("Every permission an organisation role can grant, sorted by key, with its area and what it lets a person do. The set is fixed by the product. It changes nothing.");
    }

    private static void MapPeople(RouteGroupBuilder api, RouteGroupBuilder tenant)
    {
        tenant.MapGet("/members", (int? limit, int? offset, MembersLogic logic, Settings settings, CancellationToken ct) =>
                logic.List(Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(P.MembersManage)
            .WithTags("Identity")
            .WithName("listMembers")
            .WithSummary("See the members of your organisation")
            .WithDescription("Every member, current and removed, in the order they first signed in, with roles, teams, title and live sessions. It changes nothing.");

        tenant.MapPatch("/members/{userId:guid}", (Guid userId, MemberPatch body, HttpContext http, MembersLogic logic, CancellationToken ct) =>
                logic.Update(userId, body, body.RoleKeys is null ? null : Gates.EnforceStepUp(http), ct))
            .RequirePermission(P.MembersManage)
            .WithTags("Identity")
            .WithName("updateMember")
            .WithSummary("Change a member's custom roles or title")
            .WithDescription("Sets the custom roles a member holds and their title. System roles come from Entra ID app roles and stay as Entra ID sets them. Sending `roleKeys` needs a fresh step-up; the title alone needs none. Errors: `step_up_required` (403); `unknown_key` (422) for a role that is not active; `system_role` (422) for a system role; `last_admin` (409) when nobody else would hold `members.manage`; `not_found` (404) for a person who is not a current member.");

        tenant.MapPut("/members/{userId:guid}/teams", (Guid userId, MemberTeamsBody body, MembersLogic logic, CancellationToken ct) =>
                logic.SetTeams(userId, body, ct))
            .RequirePermission(P.MembersManage)
            .WithTags("Identity")
            .WithName("setMemberTeams")
            .WithSummary("Set the teams a member is in")
            .WithDescription("Replaces the member's teams with one audit event naming the keys before and after. Errors: `unknown_member` (422) for a person who is not a current member; `unknown_key` (422) for a team that does not exist or is retired.");

        tenant.MapGet("/members/{userId:guid}/sessions", (Guid userId, MembersLogic logic, CancellationToken ct) => logic.Sessions(userId, ct))
            .RequirePermission(P.MembersManage)
            .WithTags("Identity")
            .WithName("listMemberSessions")
            .WithSummary("See where a member is signed in")
            .WithDescription("The member's live sessions, the most recently used first. Errors: `not_found` (404) for a person who is not a current member.");

        tenant.MapDelete("/members/{userId:guid}/sessions", async (Guid userId, MembersLogic logic, CancellationToken ct) =>
            {
                await logic.RevokeSessions(userId, ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(P.MembersManage)
            .WithTags("Identity")
            .WithName("revokeMemberSessions")
            .WithSummary("Sign a member out everywhere")
            .WithDescription("Ends every live session of the member, each with a security log entry and an audit event. Answers 204. Errors: `not_found` (404) for a person who is not a current member.");

        tenant.MapGet("/members/{userId:guid}/open-work", (Guid userId, RemovalLogic logic, CancellationToken ct) => logic.OpenWork(userId, ct))
            .RequirePermission(P.MembersManage)
            .WithTags("Tenants")
            .WithName("getMemberOpenWork")
            .WithSummary("See what a member still owns before you remove them")
            .WithDescription("Counts the open work the member owns or takes part in, by kind. It changes nothing. Errors: `not_found` (404) for a person who is not a current member.");

        tenant.MapPost("/members/{userId:guid}/remove", async (Guid userId, TenantMemberRemoveBody body, RemovalLogic logic, CancellationToken ct) =>
            {
                await logic.Remove(userId, body, ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(P.MembersManage)
            .RequireStepUp()
            .WithTags("Tenants")
            .WithName("removeMember")
            .WithSummary("Remove a member, handing their work to someone else")
            .WithDescription("Moves the member's open work to the person named, takes them out of their teams, deactivates the membership and ends their sessions. Entra ID can no longer sign them in here. Errors: `step_up_required` (403); `reassignment_required` (422) while work of a kind is left without a new owner; `unknown_member` (422) for a new owner who is not another current member, or a case owner who does not work cases; `unknown_key` (422) for a team that does not exist; `validation_error` (422) for a malformed list; `last_admin` (409); `not_found` (404).");

        tenant.MapGet("/roles", (MembersLogic logic, CancellationToken ct) => logic.Roles(ct))
            .RequirePerson()
            .WithTags("Identity")
            .WithName("listRoles")
            .WithSummary("List your organisation's roles")
            .WithDescription("The active roles in the list's order, each with its labels, usage note and permissions. Any signed-in member may read them. It changes nothing.");

        tenant.MapPost("/roles", async (RoleCreate body, MembersLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.CreateRole(body, ct)))
            .RequirePermission(P.RolesManage)
            .RequireStepUp()
            .WithTags("Identity")
            .WithName("createRole")
            .WithSummary("Create a custom role")
            .WithDescription("A role composed of organisation permissions that an administrator gives to members here. Answers 201. Errors: `key_required` (422); `duplicate_key` (409); `label_required` (422); `unknown_key` (422) for an unknown permission or language; `step_up_required` (403).");

        tenant.MapPatch("/roles/{key}", (string key, RolePatch body, HttpContext http, MembersLogic logic, CancellationToken ct) =>
                logic.UpdateRole(key, body, body.Permissions is null ? null : Gates.EnforceStepUp(http), ct))
            .RequirePermission(P.RolesManage)
            .WithTags("Identity")
            .WithName("updateRole")
            .WithSummary("Relabel a role or change its permissions")
            .WithDescription("Sending `permissions` needs a fresh step-up; relabelling needs none. Errors: `step_up_required` (403); `system_role` (422) for a change of a system role's permissions; `label_required` (422); `unknown_key` (422); `not_found` (404).");

        tenant.MapPost("/roles/{key}/retire", (string key, MembersLogic logic, CancellationToken ct) => logic.RetireRole(key, ct))
            .RequirePermission(P.RolesManage)
            .WithTags("Identity")
            .WithName("retireRole")
            .WithSummary("Retire a custom role")
            .WithDescription("A retired role can no longer be given. Errors: `role_in_use` (409) while a current member holds it; `system_role` (422) for a system role; `not_found` (404).");

        tenant.MapGet("/teams", (int? limit, int? offset, MembersLogic logic, Settings settings, CancellationToken ct) =>
                logic.Teams(Paging.Validate(settings, limit, offset), ct))
            .RequirePerson()
            .WithTags("Tenants")
            .WithName("listTeams")
            .WithSummary("See your organisation's teams")
            .WithDescription("Active and retired teams in the list's order, each with its department, mailbox and active member count. Any signed-in member may read them. It changes nothing.");

        tenant.MapGet("/security-log", (int? limit, int? offset, MembersLogic logic, Settings settings, CancellationToken ct) =>
                logic.SecurityLog(Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(P.SecurityManage)
            .WithTags("Identity")
            .WithName("listSecurityLog")
            .WithSummary("Read the security log")
            .WithDescription("Sign-ins, refusals, step-ups and sessions ended, newest first. The log is append-only. It changes nothing.");

        api.MapGet("/reference/people", (string? permission, MembersLogic logic, CancellationToken ct) => logic.People(permission, ct))
            .RequirePerson()
            .WithTags("Tenants")
            .WithName("listPeople")
            .WithSummary("Pick a person from your organisation")
            .WithDescription("Active members as ids and names, by name, and nothing else about them. `permission`, at most 64 characters, narrows the list to those whose roles grant it. Errors: `unknown_key` (422) for a permission that is not an organisation permission; `validation_error` (422) for one longer than 64 characters.");
    }
}
