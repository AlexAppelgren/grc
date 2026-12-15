using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using static ComplianceWatch.Modules.Governance.GovernanceModule;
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
        services.AddScoped<OrgUnitsLogic>();
        services.AddScoped<RegisterLookupLogic>();
        services.AddSingleton(sp => RegistersSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddHttpClient(LiveRegisters.Client, (sp, http) => http.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<RegistersSettings>().TimeoutSeconds))
            .ConfigurePrimaryHttpMessageHandler(sp => LiveRegisters.Handler(sp.GetRequiredService<Agents.FetchSettings>().EgressProxyUrl));
        services.AddSingleton<IRegisters>(sp => sp.GetRequiredService<Settings>().MockAdapters
            ? ActivatorUtilities.CreateInstance<MockRegisters>(sp) : ActivatorUtilities.CreateInstance<LiveRegisters>(sp));
        services.AddScoped<IOutboxHandler, RegisterLookupRunner>();
        services.AddScoped<IScheduledJob, RegisterRecheck>();
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var tenant = api.MapGroup("/tenant");
        MapProfile(api, tenant);
        MapPeople(api, tenant);
        MapUnits(tenant);
        MapRegisters(tenant);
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

        tenant.MapGet("/members/{userId:guid}", (Guid userId, MembersLogic logic, CancellationToken ct) => logic.Get(userId, ct))
            .RequirePermission(P.MembersManage)
            .WithTags("Identity")
            .WithName("getMember")
            .WithSummary("See one member of your organisation")
            .WithDescription("One member, current or removed, with roles, teams, title and live sessions, as the list gives them. It changes nothing. Errors: `not_found` (404) for a person who was never a member.");

        tenant.MapPatch("/members/{userId:guid}", (Guid userId, MemberPatch body, HttpContext http, MembersLogic logic, CancellationToken ct) =>
                logic.Update(userId, body, body.RoleKeys is null ? null : Gates.EnforceStepUp(http), ct))
            .RequirePermission(P.MembersManage)
            .WithTags("Identity")
            .WithName("updateMember")
            .WithSummary("Change a member's custom roles or title")
            .WithDescription("Sets the custom roles a member holds and their title. System roles come from Entra ID app roles and stay as Entra ID sets them. Sending `roleKeys` needs a fresh step-up; the title alone needs none. Nobody changes their own roles. Errors: `step_up_required` (403); `own_roles` (422) for the caller's own roles; `unknown_key` (422) for a role that is not active; `system_role` (422) for a system role; `last_admin` (409) when nobody else would hold `members.manage`; `not_found` (404) for a person who is not a current member.");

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
            .WithDescription("Sending `permissions` needs a fresh step-up; relabelling needs none. Nobody changes the permissions of a role they hold themselves. Errors: `step_up_required` (403); `own_roles` (422) for a role the caller holds; `system_role` (422) for a change of the permissions of a system role or a role an Entra ID app role grants; `label_required` (422); `unknown_key` (422); `not_found` (404).");

        tenant.MapPost("/roles/{key}/retire", (string key, MembersLogic logic, CancellationToken ct) => logic.RetireRole(key, ct))
            .RequirePermission(P.RolesManage)
            .WithTags("Identity")
            .WithName("retireRole")
            .WithSummary("Retire a custom role")
            .WithDescription("A retired role can no longer be given. Errors: `role_in_use` (409) while a current member holds it; `system_role` (422) for a system role or a role an Entra ID app role grants; `not_found` (404).");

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

    private static void MapUnits(RouteGroupBuilder tenant)
    {
        tenant.MapGet("/org-units", (int? limit, int? offset, OrgUnitsLogic logic, Settings settings, CancellationToken ct) =>
                logic.List(Paging.Validate(settings, limit, offset), ct))
            .RequirePerson()
            .WithTags("Tenants")
            .WithName("listOrgUnits")
            .WithSummary("See your bank's groups, legal entities and departments")
            .WithDescription("Every unit of the organisation, one page at a time by name, deactivated ones included and marked: the group, the legal entities with their registration number, LEI, country, legal-entity term, licences, register facts with what each line brings into scope, and scope exclusions, and the business areas, units and functions with their head. Any signed-in member may read it. It changes nothing and writes no audit event. Errors: `validation_error` (422) for a limit or offset out of range.");

        tenant.MapPost("/org-units", async (TenantOrgUnitBody body, OrgUnitsLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Create(body, ct)))
            .RequirePermission(P.VocabManage)
            .WithTags("Tenants")
            .WithName("createOrgUnit")
            .WithSummary("Add a legal entity or department to your bank's organisation")
            .WithDescription("Adds one unit under the parent the body names and answers 201 with it. Needs `vocab.manage`; no step-up. Audited as `org_unit.created`. Errors: `validation_error` (422) for a blank or multi-line name, an unknown kind, an LEI that is not 20 letters and digits, a country that is not two letters, or a registration number, LEI, country or term on a unit that is not a legal entity; `unknown_key` (422) for a term that is not a legal-entity term; `unknown_member` (422) for a head who is not an active member; `not_found` (404) for an unknown parent.");

        tenant.MapPatch("/org-units/{orgUnitId:guid}", (Guid orgUnitId, TenantOrgUnitPatch body, HttpContext http, OrgUnitsLogic logic, CancellationToken ct) =>
                logic.Update(orgUnitId, body, OptionalIfMatch(http), ct))
            .RequirePermission(P.VocabManage)
            .WithTags("Tenants")
            .WithName("updateOrgUnit")
            .WithSummary("Rename, move, re-head or deactivate a unit of your bank")
            .WithDescription("Changes the fields the body sends and answers with the unit as it now stands. The kind never changes; `active: false` deactivates and nothing is deleted. Send `If-Match` with the version last read. Needs `vocab.manage`; no step-up. Audited as `org_unit.updated` with every changed field before and after. Errors: `not_found` (404) for an unknown unit or parent; `stale_write` (409) for an old `If-Match`; `validation_error` (422) for an `If-Match` that is not a version, a parent that is the unit itself or sits under it, or a legal entity's field on another kind of unit; `unknown_key` (422); `unknown_member` (422).");

        tenant.MapPost("/org-units/{orgUnitId:guid}/licences", async (Guid orgUnitId, TenantLicenceBody body, OrgUnitsLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.CreateLicence(orgUnitId, body, ct)))
            .RequirePermission(P.VocabManage)
            .WithTags("Tenants")
            .WithName("createLicence")
            .WithSummary("Record a licence or certificate a legal entity holds")
            .WithDescription("Records a licence an authority granted, or a certificate with its issuer, number, scope statement, validity, next audit and owner, on one legal entity, and answers 201 with it. Nothing about the scope, the obligations or their applicability changes. Needs `vocab.manage`; no step-up. Audited as `licence.created`; the scope note and statement are named in `rewritten`, never copied. Errors: `not_found` (404) for an unknown unit; `validation_error` (422) for a unit that is not a legal entity, a missing type, or an end date before its start; `unknown_key` (422) for a type or service that is not a term obligations are scoped with; `unknown_member` (422) for an owner who is not an active member.");

        tenant.MapPatch("/licences/{licenceId:guid}", (Guid licenceId, TenantLicencePatch body, HttpContext http, OrgUnitsLogic logic, CancellationToken ct) =>
                logic.UpdateLicence(licenceId, body, OptionalIfMatch(http), ct))
            .RequirePermission(P.VocabManage)
            .WithTags("Tenants")
            .WithName("updateLicence")
            .WithSummary("Change or withdraw a licence or certificate")
            .WithDescription("Changes the fields the body sends and answers with the row as it now stands. A licence is withdrawn by setting `withdrawnOn`, never deleted. Send `If-Match` with the version last read. Needs `vocab.manage`; no step-up. Audited as `licence.updated` with every changed field before and after, the scope note and statement named in `rewritten`. Errors: `not_found` (404); `stale_write` (409); `validation_error` (422) for an `If-Match` that is not a version or an end date before its start; `unknown_key` (422); `unknown_member` (422).");

        tenant.MapGet("/products", (int? limit, int? offset, OrgUnitsLogic logic, Settings settings, CancellationToken ct) =>
                logic.Products(Paging.Validate(settings, limit, offset), ct))
            .RequirePerson()
            .WithTags("Tenants")
            .WithName("listProducts")
            .WithSummary("See the products your bank offers and how each is scoped")
            .WithDescription("The products, one page at a time by name, planned, live and retired, each with its scope terms, unit and owner. Any signed-in member may read it. It changes nothing. Errors: `validation_error` (422) for a limit or offset out of range.");

        tenant.MapPost("/products", async (TenantProductBody body, OrgUnitsLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.CreateProduct(body, ct)))
            .RequirePermission(P.VocabManage)
            .WithTags("Tenants")
            .WithName("createProduct")
            .WithSummary("Add a product and describe its scope")
            .WithDescription("Adds a product with its scope in the library's terms and answers 201 with it. Needs `vocab.manage`; no step-up. Audited as `product.created`; the description is named in `rewritten`, never copied. Errors: `validation_error` (422) for a blank or multi-line name, a name already used or an unknown status; `unknown_key` (422) for a term that is not a term obligations are scoped with; `unknown_member` (422); `not_found` (404) for an unknown unit.");

        tenant.MapPatch("/products/{productId:guid}", (Guid productId, TenantProductPatch body, HttpContext http, OrgUnitsLogic logic, CancellationToken ct) =>
                logic.UpdateProduct(productId, body, OptionalIfMatch(http), ct))
            .RequirePermission(P.VocabManage)
            .WithTags("Tenants")
            .WithName("updateProduct")
            .WithSummary("Change, rescope or retire a product")
            .WithDescription("Changes the fields the body sends and answers with the product as it now stands; `status: retired` retires it and nothing is deleted. Send `If-Match` with the version last read. Needs `vocab.manage`; no step-up. Audited as `product.updated` with every changed field before and after, the description named in `rewritten`. Errors: `not_found` (404) for an unknown product or unit; `stale_write` (409); `validation_error` (422) for an `If-Match` that is not a version or a name already used; `unknown_key` (422); `unknown_member` (422).");
    }

    private static void MapRegisters(RouteGroupBuilder tenant)
    {
        tenant.MapPost("/register-lookups", async (RegisterLookupBody body, RegisterLookupLogic logic, CancellationToken ct) =>
                TypedResults.Accepted((string?)null, await logic.Start(body.Query, ct)))
            .RequirePermission(P.VocabManage)
            .WithTags("Tenants")
            .WithName("startRegisterLookup")
            .WithSummary("Look your companies up in the public registers")
            .WithDescription("Starts a lookup of an organisation number or an LEI and answers 202 at once with the queued job; the worker reads the registers. Poll `GET /tenant/register-lookups/{lookupId}` until it has `succeeded` or `failed`. Only the number typed leaves the bank, to GLEIF and Finansinspektionen, and nothing reaches a model. Needs `vocab.manage`; no step-up: nothing in the organisation changes until the result is applied. Audited as `register_lookup.started` and, when the worker is done, `register_lookup.finished`. Errors: `invalid_query` (422) for a query that is neither a registration number nor an LEI; `lookup_in_progress` (409) while another lookup is queued or running; `rate_limited` (429) once REGISTERS_LOOKUPS_PER_HOUR lookups started in the last hour. A lookup that finds nothing still answers 202; the job then fails with `lookup_not_found`, `lookup_ambiguous` or `register_unavailable` in `error`.");

        tenant.MapGet("/register-lookups/{lookupId:guid}", (Guid lookupId, RegisterLookupLogic logic, CancellationToken ct) => logic.Read(lookupId, ct))
            .RequirePermission(P.VocabManage)
            .WithTags("Tenants")
            .WithName("getRegisterLookup")
            .WithSummary("See what a lookup in the public registers found")
            .WithDescription("Where a lookup stands and, once it succeeded, every company it found, parents first, with GLEIF's record, the register's facts where a register read covers the company's country, whether the organisation already has it, whether to tick it, its legal-entity type and the lines that map to no scope term. Needs `vocab.manage`. It changes nothing. Errors: `not_found` (404) for an unknown lookup.");

        tenant.MapPost("/register-lookups/{lookupId:guid}/apply", (Guid lookupId, RegisterApplyBody body, RegisterLookupLogic logic, CancellationToken ct) =>
                logic.Apply(lookupId, body, ct))
            .RequirePermission(P.VocabManage)
            .WithTags("Tenants")
            .WithName("applyRegisterLookup")
            .WithSummary("Add the chosen companies from the public registers to your organisation")
            .WithDescription("Adds the companies the body names, by LEI, from a lookup that succeeded, parents first. A company the organisation already has (the same LEI, or the same registration number in the same country) is linked and left as it is; any other is added as a legal entity under the nearest chosen company above it, else under the group. Each company with register facts gets them stored. No licence row and no scope term is written. Needs `vocab.manage`; no step-up. Audited as `org_unit.created` per company added, `register_entry.created` or `register_entry.changed` per company's facts, and `register_lookup.applied` with the counts. Errors: `lookup_not_done` (409) for a lookup that has not succeeded; `unknown_lei` (422) for an LEI the lookup did not find; `validation_error` (422) for an empty list or more than 100; `not_found` (404) for an unknown lookup.");
    }
}
