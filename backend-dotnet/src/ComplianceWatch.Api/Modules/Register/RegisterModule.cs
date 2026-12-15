using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// The register (REG-01 to REG-08): whether each obligation applies to the bank, its legal
/// entities and a standard's units, and, as a separate fact, how the bank complies; gaps and
/// risk acceptance, internal links, interpretations, recurring duties and the agent's read.
/// </summary>
public sealed class RegisterModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => RegisterSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<RegisterReading>();
        services.AddScoped<EntryLogic>();
        services.AddScoped<DutiesLogic>();
        services.AddScoped<ApplicabilityLogic>();
        services.AddScoped<GapsLogic>();
        services.AddScoped<LinksLogic>();
        services.AddScoped<UnitsLogic>();
        services.AddScoped<CompanyView>();
        services.AddScoped<DecideAll>();
        services.AddScoped<ReasonDraft>();
        services.AddScoped<AgentRead>();
        services.AddScoped<Panels>();
        services.AddScoped<IOutboxHandler, DecideAllRunner>();
        services.AddScoped<Me.IMeCounter, RiskAcceptanceCounter>();
    }

    /// <summary>If-Match when sent: absent means no check was asked for; present and not a version is 422.</summary>
    private static int? OptionalIfMatch(HttpContext http)
    {
        var raw = http.Request.Headers.IfMatch.ToString();
        if (raw.Length == 0) return null;
        var version = raw.Trim().Trim('"').Replace("W/", "", StringComparison.Ordinal).Trim('"');
        return int.TryParse(version, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw Problems.Of("validation_error", "If-Match must be the version you last read.");
    }

    private const string Paged = " Paged by `limit` (1 to 100, default 20) and `offset`; 422 `validation_error` outside those bounds.";

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var g = api.MapGroup("").WithTags("Register");

        // ---- The register entry ----

        g.MapGet("/obligations/{obligationId:guid}/register", (Guid obligationId, Panels panels, CancellationToken ct) => panels.Read(obligationId, ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("getRegisterEntry")
            .WithSummary("See whether an obligation applies to your bank and how you comply")
            .WithDescription("The bank's register row for the obligation, with version 0 and the default status when nobody has written it yet, its legal entities' rows, the current interpretation, and the first page of each panel: gaps, assessments, internal links, units, participants, problem reports (with `problems.report`) and comments (with `library.read`). `changes` is null in this edition. Errors: `not_found` (404).");

        g.MapPatch("/obligations/{obligationId:guid}/register", (Guid obligationId, RegisterPatch body, HttpContext http, EntryLogic logic, CancellationToken ct) =>
                logic.Update(obligationId, body, IfMatch.Required(http), ct))
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("updateRegister")
            .WithSummary("Record how your bank complies with an obligation")
            .WithDescription("Sets the compliance status, risk, owners, team, process, system, evidence location and next review of the bank's row; a status change writes an assessment. Applicability is set elsewhere and never here. Errors: `validation_error` (422) without If-Match; `stale_write` (409) on an old version; `invalid_transition` (409) for a status outside not assessed while the obligation does not apply; `unknown_key` (422) for a key the bank's list does not hold; `unknown_member` (422) for an owner who is not an active member; `not_found` (404).");

        g.MapPatch("/obligations/{obligationId:guid}/register/entities/{orgUnitId:guid}",
                (Guid obligationId, Guid orgUnitId, RegisterEntityPatch body, HttpContext http, EntryLogic logic, CancellationToken ct) =>
                    logic.UpdateEntity(obligationId, orgUnitId, body, IfMatch.Required(http), ct))
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("updateRegisterEntity")
            .WithSummary("Record how one of your legal entities complies with an obligation")
            .WithDescription("The same as `updateRegister` for one legal entity's row, created on first write. Errors: `validation_error` (422) without If-Match; `stale_write` (409); `invalid_transition` (409); `unknown_key` and `unknown_member` (422); `not_found` (404) for an obligation or an entity it does not span.");

        g.MapGet("/obligations/{obligationId:guid}/register/entities", (Guid obligationId, RegisterReading reading, CancellationToken ct) =>
                reading.SpannedOf(obligationId, ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listSpannedEntities")
            .WithSummary("See which of your legal entities an obligation spans")
            .WithDescription("The bank's active legal entities the obligation's scope reaches, by name. An empty list is an answer, not an error.");

        g.MapGet("/obligations/{obligationId:guid}/assessments", (Guid obligationId, int? limit, int? offset, Settings settings, RegisterReading reading, EntryLogic logic, CancellationToken ct) =>
                Assessments(obligationId, Paging.Validate(settings, limit, offset), reading, logic, ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listAssessments")
            .WithSummary("See every earlier assessment of an obligation, with who and when")
            .WithDescription("The append-only assessments of the bank's row and its entities' rows, newest first. Errors: `not_found` (404)." + Paged);

        g.MapPut("/obligations/{obligationId:guid}/interpretation", (Guid obligationId, RegisterInterpretationBody body, HttpContext http, EntryLogic logic, CancellationToken ct) =>
                logic.SaveInterpretation(obligationId, body, OptionalIfMatch(http), ct))
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("saveInterpretation")
            .WithSummary("Write down how your bank reads a rule")
            .WithDescription("Adds a new version of the interpretation; the earlier one is kept and marked superseded. Errors: `validation_error` (422) for an empty or over-long text or a malformed If-Match; `stale_write` (409) when If-Match names an old version; `not_found` (404).");

        // ---- Applicability ----

        g.MapPut("/obligations/{obligationId:guid}/applicability", (Guid obligationId, RegisterApplicabilityBody body, HttpContext http, ApplicabilityLogic logic, CancellationToken ct) =>
                logic.Set(obligationId, body, OptionalIfMatch(http), ct))
            .RequirePermission(Permissions.ApplicabilityApprove)
            .WithName("setApplicability")
            .WithSummary("Say whether an obligation applies to your bank, a legal entity or a unit")
            .WithDescription("Sets applicability with a reason for the bank, one legal entity or one unit. One person decides (D-75): no second approval. Never touches the compliance status. A reason begun as an AI draft names `reasonDraftId`, and the draft is marked confirmed or edited. Errors: `validation_error` (422); `stale_write` (409); `not_found` (404) for an obligation, entity, unit or draft that is not here; `scope_not_applicable` (422) for a unit whose entity does not follow the standard.");

        g.MapPost("/applicability", (RegisterApplicabilityManyBody body, ApplicabilityLogic logic, CancellationToken ct) => logic.SetMany(body, ct))
            .RequirePermission(Permissions.ApplicabilityApprove)
            .WithName("setApplicabilityMany")
            .WithSummary("Set many applicability answers at once after confirming them")
            .WithDescription("One to REGISTER_BULK_MAX answers in one transaction: all are stored or none. Each target at most once. Errors: as `setApplicability`.");

        g.MapGet("/applicability/companies", (CompanyView view, CancellationToken ct) => view.ListCompanies(ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listApplicabilityCompanies")
            .WithSummary("See, company by company, how many obligations still await an answer")
            .WithDescription("Each active legal entity with the obligations of the working inventory it is offered, counted by answer and by how many nobody has decided.");

        g.MapGet("/applicability/regulations", (Guid orgUnitId, [AllowedValues("to_decide", "decided")] string? state, string? q, int? limit, int? offset, Settings settings, CompanyView view, CancellationToken ct) =>
                view.Regulations(orgUnitId, state, q, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listApplicabilityRegulations")
            .WithSummary("See the regulations that reach one of your companies")
            .WithDescription("The regulations with an obligation offered to the entity, by key, each with its counts and the register lines that brought its regime into scope. `state` is `to_decide` or `decided`; `q` matches a name, short name or reference. Errors: `not_found` (404) for an entity that is not here; `validation_error` (422)." + Paged);

        g.MapGet("/applicability/rows", (Guid orgUnitId, string instrument, [AllowedValues("to_decide", "decided")] string? state, int? limit, int? offset, Settings settings, CompanyView view, CancellationToken ct) =>
                view.Rows(orgUnitId, instrument, state, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listApplicabilityRows")
            .WithSummary("See one regulation's obligations for one company, with the answer so far")
            .WithDescription("The obligations of one regulation (by key) offered to the entity, each with its answer, reason, decider and version, and the scope terms that matched the entity. An unknown key is an empty page. Errors: `not_found` (404); `validation_error` (422)." + Paged);

        g.MapGet("/instruments/{instrumentId:guid}/applicability", (Guid instrumentId, CompanyView view, CancellationToken ct) => view.Instrument(instrumentId, ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("getInstrumentApplicability")
            .WithSummary("See how a regulation stands for your bank and for each company")
            .WithDescription("The regulation's in-scope obligations counted by the bank's answer, the compliance statuses of those that apply, and each offered entity's counts. Errors: `not_found` (404).");

        g.MapPost("/applicability/decide-all", async (RegisterDecideAllBody body, DecideAll logic, CancellationToken ct) =>
                TypedResults.Accepted((string?)null, await logic.Start(body, ct)))
            .RequirePermission(Permissions.ApplicabilityApprove)
            .WithName("decideAllApplicability")
            .WithSummary("Decide everything still unanswered for one company at once, in the background")
            .WithDescription("Starts a run that gives one answer and one reason to every obligation offered to the entity that nobody has answered, narrowed to one regulation or to the selected obligations; 202 with the run's state, read later with `readDecideAllApplicability`. Each answer is set and audited as `setApplicability` sets it; the run stops when the person loses the permission or membership or the entity goes. Errors: `decision_running` (409) while the person's earlier run is still moving; `not_found` (404); `validation_error` (422).");

        g.MapGet("/applicability/decide-all", (DecideAll logic, CancellationToken ct) => logic.Read(ct))
            .RequirePermission(Permissions.ApplicabilityApprove)
            .WithName("readDecideAllApplicability")
            .WithSummary("Read how far your Decide all run has come")
            .WithDescription("The caller's latest run: idle, running or finished, with its counts and first refusals. Kept for REGISTER_DECIDE_ALL_KEEP_S after it last moved.");

        g.MapPost("/applicability/reason-draft", (RegisterReasonDraftBody body, ReasonDraft logic, CancellationToken ct) => logic.Draft(body, ct))
            .RequirePermission(Permissions.ApplicabilityApprove)
            .WithName("draftApplicabilityReason")
            .WithSummary("Have AI draft the reason for an applicability answer from the licence facts")
            .WithDescription("Drafts a reason from the entity's licence facts and the regulations' facts, each line screened for embedded instructions, the call logged in the AI log. The text is labelled as AI until the person sends it with `reasonDraftId`. Errors: `feature_off` (403) when AI is off; `rate_limited` (429); `draft_refused` (422) for a private regulation or a standard; `model_unavailable` (503); `not_found` (404); `validation_error` (422).");

        // ---- Gaps ----

        g.MapGet("/obligations/{obligationId:guid}/gaps", (Guid obligationId, int? limit, int? offset, Settings settings, GapsLogic logic, CancellationToken ct) =>
                logic.ForObligation(obligationId, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listObligationGaps")
            .WithSummary("See the gaps your bank has recorded on an obligation")
            .WithDescription("By target date, undated last. Errors: `not_found` (404)." + Paged);

        g.MapPost("/obligations/{obligationId:guid}/gaps", async (Guid obligationId, RegisterGapBody body, GapsLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Create(obligationId, body, ct)))
            .RequirePermission(Permissions.GapsEdit)
            .WithName("createGap")
            .WithSummary("Record a gap with an owner, a severity, a target date and a plan")
            .WithDescription("Records a gap on the bank's row, an entity's row or a unit; only where the obligation applies. Errors: `does_not_apply` (409); `unknown_key` (422); `unknown_member` (422); `unknown_unit` (422); `validation_error` (422) for an owner and a team together or a text of the wrong length; `not_found` (404).");

        g.MapGet("/gaps", (string? status, string? severity, Guid? owner, Guid? entity, DateOnly? targetFrom, DateOnly? targetTo, int? limit, int? offset, Settings settings, GapsLogic logic, CancellationToken ct) =>
                logic.List(status, severity, owner, entity, targetFrom, targetTo, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listRegisterGaps")
            .WithSummary("See every gap across your register")
            .WithDescription("Filtered by status key, severity key, owner, legal entity and target date range, by target date." + Paged);

        g.MapPatch("/gaps/{gapId:guid}", (Guid gapId, RegisterGapPatch body, HttpContext http, GapsLogic logic, CancellationToken ct) =>
                logic.Update(gapId, body, OptionalIfMatch(http), ct))
            .RequirePermission(Permissions.GapsEdit)
            .WithName("updateGap")
            .WithSummary("Amend a gap or move it on")
            .WithDescription("Amends the facts or moves the status between open, remediating and closed; a risk is accepted only through the acceptance routes. Errors: `stale_write` (409) without If-Match or on an old version; `invalid_transition` (409); `request_pending` (409) while an acceptance waits; `unknown_key` and `unknown_member` (422); `not_found` (404).");

        g.MapPost("/gaps/{gapId:guid}/accept-risk", (Guid gapId, RegisterRiskAcceptanceBody body, GapsLogic logic, CancellationToken ct) =>
                logic.RequestAcceptance(gapId, body, ct))
            .RequirePermission(Permissions.GapsEdit)
            .WithName("requestRiskAcceptance")
            .WithSummary("Ask for a gap's risk to be accepted")
            .WithDescription("Asks a second person to accept the gap's risk, with a reason key and a note. Errors: `invalid_transition` (409) for a closed or accepted gap; `request_pending` (409) when one already waits; `unknown_key` (422); `not_found` (404).");

        g.MapPost("/gaps/{gapId:guid}/accept-risk/approve", (Guid gapId, Caller caller, GapsLogic logic, CancellationToken ct) =>
                logic.ApproveAcceptance(gapId, caller.StepUpEventId!.Value, ct))
            .RequirePermission(Permissions.RiskAcceptApprove)
            .RequireStepUp()
            .WithName("approveRiskAcceptance")
            .WithSummary("Approve accepting a gap's risk as the second person")
            .WithDescription("Accepts the waiting risk; four eyes: never the person who asked, which a check constraint enforces as well. Needs a fresh step-up. Errors: `four_eyes_violation` (409) for the requester; `invalid_transition` (409) when no acceptance waits; `step_up_required` (403); `not_found` (404).");

        g.MapPost("/gaps/{gapId:guid}/reopen", (Guid gapId, GapsLogic logic, CancellationToken ct) => logic.Reopen(gapId, ct))
            .RequirePermission(Permissions.GapsEdit)
            .WithName("reopenGap")
            .WithSummary("Reopen a closed or risk-accepted gap")
            .WithDescription("Moves the gap back to open, clearing an accepted risk. Errors: `invalid_transition` (409) for a gap that is not closed or accepted; `not_found` (404).");

        // ---- Internal links ----

        g.MapGet("/obligations/{obligationId:guid}/internal-links", (Guid obligationId, int? limit, int? offset, Settings settings, LinksLogic logic, CancellationToken ct) =>
                logic.List(obligationId, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listInternalLinks")
            .WithSummary("See the policies, procedures and controls linked to an obligation")
            .WithDescription("Live links, oldest first. Errors: `not_found` (404)." + Paged);

        g.MapPost("/obligations/{obligationId:guid}/internal-links", async (Guid obligationId, RegisterInternalLinkBody body, LinksLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Add(obligationId, body, ct)))
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("addInternalLink")
            .WithSummary("Link one of your policies, procedures or controls to an obligation")
            .WithDescription("Links a picked item, or creates the item from this call. A URL is stored, never fetched. Errors: `already_linked` (409); `duplicate_key` (422) for a new item whose kind and name exist; `unknown_key` (422); `validation_error` (422); `not_found` (404).");

        g.MapGet("/internal-items", ([DefaultValue("")] string? q, int? limit, int? offset, Settings settings, LinksLogic logic, CancellationToken ct) =>
                logic.Items(q, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listInternalItems")
            .WithSummary("Find one of your policies, procedures or controls to link")
            .WithDescription("Active items whose name or reference contains `q`, by name." + Paged);

        g.MapDelete("/internal-links/{linkId:guid}", async (Guid linkId, LinksLogic logic, CancellationToken ct) =>
            {
                await logic.Remove(linkId, ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("removeInternalLink")
            .WithSummary("Unlink an item from an obligation")
            .WithDescription("Stamps the link removed; it is kept for history. Errors: `not_found` (404).");

        // ---- Units and the Statement of Applicability ----

        g.MapGet("/obligations/{obligationId:guid}/units", (Guid obligationId, Guid? entity, int? limit, int? offset, Settings settings, UnitsLogic logic, CancellationToken ct) =>
                logic.List(obligationId, entity, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listUnits")
            .WithSummary("See the clauses and controls a legal entity lists under a standard")
            .WithDescription("Live units by reference, of one entity or all. Errors: `not_found` (404)." + Paged);

        g.MapPost("/obligations/{obligationId:guid}/units", async (Guid obligationId, RegisterUnitBody body, UnitsLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Create(obligationId, body, ct)))
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("createUnit")
            .WithSummary("List one clause or control under a standard, in your own words")
            .WithDescription("Errors: `units_only_under_standards` (422); `scope_not_applicable` (422) when the entity's conformance does not apply; `duplicate_key` (422); `validation_error` (422); `not_found` (404).");

        g.MapPatch("/units/{unitId:guid}", (Guid unitId, RegisterUnitPatch body, HttpContext http, UnitsLogic logic, CancellationToken ct) =>
                logic.Update(unitId, body, OptionalIfMatch(http), ct))
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("updateUnit")
            .WithSummary("Rename a unit that has no history yet")
            .WithDescription("Errors: `stale_write` (409) without If-Match or on an old version; `unit_has_history` (409) once the unit has a decision, a status or a gap; `duplicate_key` (422); `not_found` (404).");

        g.MapDelete("/units/{unitId:guid}", async (Guid unitId, HttpContext http, UnitsLogic logic, CancellationToken ct) =>
            {
                await logic.Remove(unitId, OptionalIfMatch(http), ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("removeUnit")
            .WithSummary("Remove a unit that has no history yet")
            .WithDescription("Stamps the unit removed. Errors: `stale_write` (409); `unit_has_history` (409); `not_found` (404).");

        g.MapPost("/obligations/{obligationId:guid}/units/paste", (Guid obligationId, RegisterUnitPasteBody body, UnitsLogic logic, CancellationToken ct) =>
                logic.Paste(obligationId, body, ct))
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("pasteUnits")
            .WithSummary("Paste a legal entity's clauses and controls, checking them first")
            .WithDescription("A dry run (the default) says what each line would do; a commit stores every line, with its answer where one is given, or nothing when any line is refused. Lines with answers need `applicability.approve`. Errors: `permission_denied` (403) naming `applicability.approve`; `scope_not_applicable` and `units_only_under_standards` (422); `validation_error` (422); `not_found` (404).");

        g.MapGet("/obligations/{obligationId:guid}/statement-of-applicability", (Guid obligationId, Guid entity, int? limit, int? offset, Settings settings, UnitsLogic logic, CancellationToken ct) =>
                logic.Statement(obligationId, entity, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("getStatementOfApplicability")
            .WithSummary("Read a legal entity's Statement of Applicability for a standard")
            .WithDescription("The entity's conformance row and its units, each with every answer it was given. Errors: `not_found` (404), also for a standard outside the regulatory scope; `units_only_under_standards` and `scope_not_applicable` (422)." + Paged);

        // ---- Recurring duties ----

        g.MapGet("/obligations/{obligationId:guid}/duties", (Guid obligationId, int? limit, int? offset, Settings settings, DutiesLogic logic, CancellationToken ct) =>
                logic.List(obligationId, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.RegisterRead)
            .WithName("listDuties")
            .WithSummary("See the recurring duties of an obligation and when each is next due")
            .WithDescription("Active duties with their next open occurrence, by due date. Errors: `not_found` (404)." + Paged);

        g.MapPost("/duty-occurrences/{occurrenceId:guid}/complete", (Guid occurrenceId, RegisterDutyCompleteBody body, DutiesLogic logic, CancellationToken ct) =>
                logic.Complete(occurrenceId, body, ct))
            .RequirePermission(Permissions.RegisterEdit)
            .WithName("completeDutyOccurrence")
            .WithSummary("Mark a dated duty done")
            .WithDescription("Marks the occurrence done with a note and schedules the next one; repeating the call changes nothing. Errors: `not_found` (404); `validation_error` (422).");

        // ---- The agent's read ----

        g.MapGet("/register-entries", (int? limit, int? offset, Settings settings, AgentRead logic, CancellationToken ct) =>
                logic.List(Paging.Validate(settings, limit, offset), ct))
            .RequireScope(Permissions.Scopes.TenantRead)
            .WithName("listRegisterEntries")
            .WithSummary("Read your bank's register decisions as its own agent")
            .WithDescription("The bank's decisions on the obligations the agent access entry may read, while tenant reach is on: never a private obligation or a standard. Errors: `permission_denied` (403) for a key that is not an agent access entry's; `tenant_reach_off` (403)." + Paged);

        g.MapGet("/register-entries/{obligationId:guid}", (Guid obligationId, AgentRead logic, CancellationToken ct) => logic.Read(obligationId, ct))
            .RequireScope(Permissions.Scopes.TenantRead)
            .WithName("readRegisterEntry")
            .WithSummary("Read your bank's decisions on one obligation as its own agent")
            .WithDescription("One obligation's decisions, the default when nobody has decided. Errors: `not_found` (404) for one the entry may not read; `permission_denied` and `tenant_reach_off` (403).");
    }

    private static async Task<RegisterAssessmentPage> Assessments(Guid obligationId, (int, int) page, RegisterReading reading, EntryLogic logic, CancellationToken ct)
    {
        await reading.Heading(obligationId, ct);
        return await logic.Assessments(obligationId, page, ct);
    }
}
