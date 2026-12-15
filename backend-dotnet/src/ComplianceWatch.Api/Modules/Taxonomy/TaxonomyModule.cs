using System.Globalization;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>The taxonomy app's settings, read from the same environment variables, defaults and bounds as the Django edition.</summary>
public sealed class TaxonomySettings
{
    public int TenantListMaxRows { get; init; } = 500;
    public int BulkTaggingMaxRecords { get; init; } = 200;
    public int FootprintChangeMaxTerms { get; init; } = 50;
    public int FootprintEntityChangeMax { get; init; } = 200;
    public bool FootprintSoleApproverAllowed { get; init; } = true;
    public int ScopeItemDescriptionMaxChars { get; init; } = 2000;

    public static TaxonomySettings Load(IConfiguration config)
    {
        int Int(string key, int fallback, int min, int max)
        {
            if (config[key] is not { Length: > 0 } raw) return fallback;
            var value = int.Parse(raw, CultureInfo.InvariantCulture);
            return value < min || value > max ? throw new InvalidOperationException($"{key}={value} is outside {min} to {max}") : value;
        }
        bool Bool(string key, bool fallback) => config[key] is { Length: > 0 } raw
            ? raw.Trim().ToLowerInvariant() is "1" or "true" or "yes" or "on"
            : fallback;
        return new TaxonomySettings
        {
            TenantListMaxRows = Int("TENANT_LIST_MAX_ROWS", 500, 1, 100_000),
            BulkTaggingMaxRecords = Int("BULK_TAGGING_MAX_RECORDS", 200, 1, 10_000),
            FootprintChangeMaxTerms = Int("FOOTPRINT_CHANGE_MAX_TERMS", 50, 1, 1000),
            FootprintEntityChangeMax = Int("FOOTPRINT_ENTITY_CHANGE_MAX", 200, 1, 10_000),
            FootprintSoleApproverAllowed = Bool("FOOTPRINT_SOLE_APPROVER_ALLOWED", true),
            ScopeItemDescriptionMaxChars = Int("SCOPE_ITEM_DESCRIPTION_MAX_CHARS", 2000, 1, 100_000),
        };
    }
}

public sealed class TaxonomyModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => TaxonomySettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<VocabularyLogic>();
        services.AddScoped<LibraryProposals>();
        services.AddScoped<TermsLogic>();
        services.AddScoped<TaggingLogic>();
        services.AddScoped<FootprintLogic>();
        services.AddScoped<SuggestionsLogic>();
    }

    /// <summary>`If-Match` when sent: absent means the caller asked for no check; present and not a version is a 422.</summary>
    private static int? OptionalIfMatch(HttpContext http) => http.Request.Headers.IfMatch.Count == 0 || http.Request.Headers.IfMatch.ToString().Length == 0
        ? null
        : IfMatch.Required(http);

    private static Guid IdOr404(string value) => Guid.TryParse(value, out var id) ? id : throw Problems.NotFound();

    private const string Writes =
        "On one of the organisation's own lists it needs `vocab.manage`; on a shared library list it files a proposal and answers 202, " +
        "and needs `proposals.create` or `library_vocab.manage`; nothing in the library changes until a second person or agent approves it. A person's session only. ";

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var vocab = api.MapGroup("/vocab").WithTags("Taxonomy");

        vocab.MapGet("", (VocabularyLogic logic, CancellationToken ct) => logic.ListOfLists(ct))
            .RequirePerson()
            .WithName("listVocabularies")
            .WithSummary("See every list whose values can be picked and managed")
            .WithDescription("Every vocabulary list with how many active and retired values it holds and the fixed kinds its values may carry; library lists first. Not paginated: the set is short and fixed by the product. Any signed-in person.");

        vocab.MapPost("/{list_name}/reorder", ([FromRoute(Name = "list_name")] string listName, VocabularyReorderBody body, VocabularyLogic logic, CancellationToken ct) =>
                logic.Reorder(VocabularyLogic.Entry(listName), body.Keys ?? [], ct))
            .RequirePermission(Permissions.VocabManage)
            .WithName("reorderVocabulary")
            .WithSummary("Put the values of one of our lists in the order people should see them")
            .WithDescription("The keys named come first, in the order given; the rest keep their order after them. Records `vocabulary.reordered`. Errors: `permission_denied` (403) without `vocab.manage`, or on a library list naming `library_vocab.manage`; `not_found` (404) for an unknown list; `unknown_key` (422) for a key not on the list.");

        vocab.MapPost("/{list_name}/suggest", async Task<Results<Created<VocabularySuggestionRow>, Accepted<ProposalAccepted>>> (
                [FromRoute(Name = "list_name")] string listName, VocabularySuggestBody body, VocabularyLogic logic, LibraryProposals proposals, CancellationToken ct) =>
            {
                var entry = VocabularyLogic.Entry(listName);
                logic.RequireWriter();
                if (entry.IsLibrary)
                    return TypedResults.Accepted((string?)null, await proposals.ProposeCreate(entry, new VocabularyCreateBody(body.Labels, body.Key, UsageNote: body.UsageNote), ct));
                return TypedResults.Created((string?)null, await logic.Suggest(entry, body, ct));
            })
            .RequirePerson()
            .WithName("suggestVocabularyRow")
            .WithSummary("Ask for a value a list does not have yet")
            .WithDescription("Any signed-in person. On one of the organisation's own lists the suggestion waits for an admin (201, `pending`); on a library list it becomes a proposal (202). Checked like a create, with no `force`. Errors: `not_found` (404); `duplicate_key` (409) with `candidates`; `near_duplicate` (422) with `candidates`; `unknown_key` (422) for a label in an unknown language; `validation_error` (422).");

        vocab.MapGet("/{list_name}/suggestions", ([FromRoute(Name = "list_name")] string listName, int? limit, int? offset, VocabularyLogic logic, Settings settings, CancellationToken ct) =>
                logic.SuggestionsOf(listName, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.VocabManage)
            .WithName("listVocabularySuggestions")
            .WithSummary("Work through what members suggested adding to one of our lists")
            .WithDescription("The list's waiting suggestions, oldest first, paged. Errors: `permission_denied` (403) without `vocab.manage`; `not_found` (404) for an unknown list.");

        vocab.MapPost("/{list_name}/suggestions/{suggestion_id}/decline", ([FromRoute(Name = "list_name")] string listName, [FromRoute(Name = "suggestion_id")] string suggestionId,
                VocabularyLogic logic, CancellationToken ct) => logic.Decline(listName, IdOr404(suggestionId), ct))
            .RequirePermission(Permissions.VocabManage)
            .WithName("declineVocabularySuggestion")
            .WithSummary("Turn down a value a member suggested")
            .WithDescription("Records `vocabulary.suggestion_declined`. Errors: `not_found` (404) for an unknown list or suggestion; `invalid_transition` (409) when it was already answered.");

        vocab.MapGet("/{list_name}", ([FromRoute(Name = "list_name")] string listName, bool? includeRetired, VocabularyLogic logic, CancellationToken ct) =>
                logic.RowsOf(listName, includeRetired ?? false, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("listVocabularyRows")
            .WithSummary("Read the values of one list, for a picker, a filter or an agent")
            .WithDescription("Gated in the logic: a person's session, or a machine holding `library:read`; an agent access credential reads the organisation's own lists only with `tenant:read` and its tenant reach on. Retired values only with `includeRetired`. Errors: `permission_denied` (403) naming `library:read`; `tenant_reach_off` (403); `not_found` (404) for an unknown list.");

        vocab.MapPost("/{list_name}", async Task<Results<Created<VocabularyRow>, Accepted<ProposalAccepted>>> (
                [FromRoute(Name = "list_name")] string listName, VocabularyCreateBody body, VocabularyLogic logic, LibraryProposals proposals, CancellationToken ct) =>
            {
                var entry = VocabularyLogic.Entry(listName);
                if (entry.IsLibrary)
                {
                    logic.RequireWriter(Permissions.ProposalsCreate, Permissions.LibraryVocabManage);
                    return TypedResults.Accepted((string?)null, await proposals.ProposeCreate(entry, body, ct));
                }
                logic.RequireWriter(Permissions.VocabManage);
                return TypedResults.Created((string?)null, await logic.Create(entry, body, ct));
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("createVocabularyRow")
            .WithSummary("Add a value to a list")
            .WithDescription(Writes + "Records `vocabulary.created` (or `proposal.created`). Errors: `permission_denied` (403); `not_found` (404); `duplicate_key` (409) with `candidates`; `near_duplicate` (422) with `candidates` unless `force`; `list_full` (422) at TENANT_LIST_MAX_ROWS; `unknown_key` (422) for an unknown language or kind; `jurisdiction_term_mirrored` (422); `validation_error` (422).");

        vocab.MapGet("/{list_name}/{key}", ([FromRoute(Name = "list_name")] string listName, string key, VocabularyLogic logic, CancellationToken ct) =>
                logic.Detail(listName, key, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("getVocabularyRow")
            .WithSummary("Open one value of a list, with where its labels came from")
            .WithDescription("Gated in the logic like `GET /vocab/{list}`. Errors: `permission_denied` (403); `tenant_reach_off` (403); `not_found` (404) for an unknown list or key.");

        vocab.MapPatch("/{list_name}/{key}", async Task<Results<Ok<VocabularyRow>, Accepted<ProposalAccepted>>> (
                [FromRoute(Name = "list_name")] string listName, string key, VocabularyPatchBody body, HttpContext http, VocabularyLogic logic, LibraryProposals proposals, CancellationToken ct) =>
            {
                var entry = VocabularyLogic.Entry(listName);
                var expected = OptionalIfMatch(http);
                if (entry.IsLibrary)
                {
                    logic.RequireWriter(Permissions.ProposalsCreate, Permissions.LibraryVocabManage);
                    return TypedResults.Accepted((string?)null, await proposals.ProposeRelabel(entry, key, expected, body, ct));
                }
                logic.RequireWriter(Permissions.VocabManage);
                return TypedResults.Ok(await logic.Patch(entry, key, expected, body, ct));
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("updateVocabularyRow")
            .WithSummary("Rename a value, or change its note, its place or its own columns")
            .WithDescription(Writes + "The key never changes. Records `vocabulary.updated`. Errors: `permission_denied` (403); `not_found` (404); `stale_write` (409) when If-Match names an old version; `unknown_key` (422); `validation_error` (422).");

        vocab.MapPost("/{list_name}/{key}/retire", async Task<Results<Ok<VocabularyRetired>, Accepted<ProposalAccepted>>> (
                [FromRoute(Name = "list_name")] string listName, string key, VocabularyRetireBody? body, VocabularyLogic logic, LibraryProposals proposals, CancellationToken ct) =>
            {
                var entry = VocabularyLogic.Entry(listName);
                var confirm = body?.Confirm ?? false;
                if (entry.IsLibrary)
                {
                    logic.RequireWriter(Permissions.ProposalsCreate, Permissions.LibraryVocabManage);
                    return TypedResults.Accepted((string?)null, await proposals.ProposeRetire(entry, key, confirm, ct));
                }
                logic.RequireWriter(Permissions.VocabManage);
                return TypedResults.Ok(await logic.Retire(entry, key, confirm, ct));
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("retireVocabularyRow")
            .WithSummary("Stop offering a value, keeping every record that carries it")
            .WithDescription(Writes + "Retire, never delete. Records `vocabulary.retired`. Errors: `category_empty` (409) for the last value of a category; `system_row` (409); `open_work` (409) with `openWork` for a team that owns open work; `in_use` (409) with `usageCount` unless `confirm`; `invalid_transition` (409) when already retired; `not_found` (404).");

        vocab.MapPost("/{list_name}/{key}/restore", async Task<Results<Ok<VocabularyRestored>, Accepted<ProposalAccepted>>> (
                [FromRoute(Name = "list_name")] string listName, string key, VocabularyLogic logic, LibraryProposals proposals, CancellationToken ct) =>
            {
                var entry = VocabularyLogic.Entry(listName);
                if (entry.IsLibrary)
                {
                    logic.RequireWriter(Permissions.ProposalsCreate, Permissions.LibraryVocabManage);
                    return TypedResults.Accepted((string?)null, await proposals.ProposeRestore(entry, key, ct));
                }
                logic.RequireWriter(Permissions.VocabManage);
                return TypedResults.Ok(await logic.Restore(entry, key, ct));
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("restoreVocabularyRow")
            .WithSummary("Offer a retired value again")
            .WithDescription(Writes + "Records `vocabulary.restored`. Errors: `invalid_transition` (409) when the value is not retired; `not_found` (404).");

        vocab.MapPost("/{list_name}/{key}/merge", async Task<Results<Ok<VocabularyMerged>, Accepted<ProposalAccepted>>> (
                [FromRoute(Name = "list_name")] string listName, string key, bool? dryRun, VocabularyMergeBody body, VocabularyLogic logic, LibraryProposals proposals, CancellationToken ct) =>
            {
                var entry = VocabularyLogic.Entry(listName);
                if (entry.IsLibrary)
                {
                    logic.RequireWriter(Permissions.ProposalsCreate, Permissions.LibraryVocabManage);
                    var result = await proposals.ProposeMerge(entry, key, body.Into, dryRun ?? false, ct);
                    return result is VocabularyMerged preview ? TypedResults.Ok(preview) : TypedResults.Accepted((string?)null, (ProposalAccepted)result);
                }
                logic.RequireWriter(Permissions.VocabManage);
                return TypedResults.Ok(await logic.Merge(entry, key, body.Into, dryRun ?? false, ct));
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("mergeVocabularyRow")
            .WithSummary("Fold a duplicate value into the one to keep")
            .WithDescription(Writes + "Every record carrying the value moves to the one kept, in one audited transaction (`vocabulary.merged`), and the value is retired; `dryRun=true` previews and writes nothing. Errors: `system_row` (409); `duplicate_key` (409) when moving would make twins that must be resolved first; `invalid_transition` (409); `not_found` (404); `validation_error` (422) for the same value or values of different kinds.");

        var terms = api.MapGroup("/taxonomy/terms").WithTags("Taxonomy");

        terms.MapGet("", (string? dimension, bool? includeRetired, TermsLogic logic, CancellationToken ct) => logic.TermsOf(dimension, includeRetired ?? false, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("listTerms")
            .WithSummary("See the terms we can choose in our regulatory scope and tag records with")
            .WithDescription("Gated in the logic: a person's session, or a machine holding `library:read`. Errors: `permission_denied` (403) naming `library:read`; `unknown_key` (422) for an unknown dimension.");

        terms.MapPost("", async Task<Accepted<ProposalAccepted>> (TaxonomyTermCreateBody body, VocabularyLogic logic, LibraryProposals proposals, CancellationToken ct) =>
            {
                logic.RequireWriter(Permissions.ProposalsCreate, Permissions.LibraryVocabManage);
                return TypedResults.Accepted((string?)null, await proposals.ProposeTermCreate(body, ct));
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("createTerm")
            .WithSummary("Propose a new taxonomy term for the shared library")
            .WithDescription("Gated in the logic: `proposals.create` or `library_vocab.manage`, a person's session. Files a proposal (202). Errors: `permission_denied` (403); `jurisdiction_term_mirrored` (422) for a dimension mirroring the jurisdictions; `unknown_key` (422); `duplicate_key` (409); `validation_error` (422).");

        terms.MapPatch("/{term_id}", async Task<Accepted<ProposalAccepted>> ([FromRoute(Name = "term_id")] string termId, VocabularyPatchBody body, HttpContext http,
                VocabularyLogic logic, LibraryProposals proposals, CancellationToken ct) =>
            {
                logic.RequireWriter(Permissions.ProposalsCreate, Permissions.LibraryVocabManage);
                return TypedResults.Accepted((string?)null, await proposals.ProposeTermUpdate(IdOr404(termId), OptionalIfMatch(http), body, ct));
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("updateTerm")
            .WithSummary("Propose a change to a taxonomy term's labels, note or order")
            .WithDescription("Gated in the logic like `POST /taxonomy/terms`. Files a proposal (202). Errors: `permission_denied` (403); `not_found` (404); `jurisdiction_term_mirrored` (422); `stale_write` (409) when If-Match names an old version.");

        var footprint = api.MapGroup("/tenant/footprint").WithTags("Taxonomy");

        footprint.MapGet("", (FootprintLogic logic, CancellationToken ct) => logic.View(ct))
            .RequirePerson()
            .WithName("getFootprint")
            .WithSummary("See our regulatory scope")
            .WithDescription("Every dimension with its chosen terms, the request waiting for a decision, every country's level and the scope items in scope. Any signed-in person.");

        footprint.MapGet("/requests", (int? limit, int? offset, FootprintLogic logic, Settings settings, CancellationToken ct) =>
                logic.Requests(Paging.Validate(settings, limit, offset), ct))
            .RequirePerson()
            .WithName("listFootprintRequests")
            .WithSummary("See the regulatory scope changes asked for and decided")
            .WithDescription("Newest first, paged, with `soleApprover` for the caller. Any signed-in person.");

        footprint.MapPost("/requests", async Task<Results<Ok<FootprintDryRun>, Created<FootprintRequestRow>>> (FootprintRequestBody body, bool? dryRun, FootprintLogic logic, CancellationToken ct) =>
            {
                var result = await logic.Create(body, dryRun ?? false, ct);
                return result is FootprintDryRun preview ? TypedResults.Ok(preview) : TypedResults.Created((string?)null, (FootprintRequestRow)result);
            })
            .RequirePermission(Permissions.FootprintRequest)
            .WithName("createFootprintRequest")
            .WithSummary("Ask for a change to our regulatory scope")
            .WithDescription("Previews with `dryRun=true` (200, writes nothing); otherwise files the request (201), which a second person approves. Records `footprint.change_requested`. Errors: `request_pending` (409) while another waits; `unknown_key` (422); `source_not_public` (422); `description_too_long` (422); `not_a_legal_entity` (422); `dimension_not_narrowable` (422); `validation_error` (422).");

        footprint.MapGet("/suggestions", (SuggestionsLogic logic, CancellationToken ct) => logic.Suggestions(ct))
            .RequirePermission(Permissions.FootprintRequest)
            .WithName("getFootprintSuggestions")
            .WithSummary("See the regulatory scope our companies' public register facts suggest")
            .WithDescription("Terms to add and remove and each company's own exclusions, with the register lines behind them. Changes nothing.");

        footprint.MapPost("/requests/{request_id}/approve", (([FromRoute(Name = "request_id")] string requestId, FootprintDecisionBody? body, HttpContext http, Caller caller,
                FootprintLogic logic, CancellationToken ct) =>
                logic.Approve(IdOr404(requestId), OptionalIfMatch(http), body ?? new FootprintDecisionBody(), caller.StepUpEventId!.Value, ct)))
            .RequirePermission(Permissions.FootprintApprove)
            .RequireStepUp()
            .WithName("approveFootprintRequest")
            .WithSummary("Approve a regulatory scope change")
            .WithDescription("Needs `footprint.approve` and a fresh step-up. Switches every term, scope item and company line, each with a history row and an audit event. Errors: `step_up_required` (403); `four_eyes_violation` (409) for the requester unless they are the only approver (D-125); `invalid_transition` (409) when already decided; `stale_write` (409); `not_found` (404).");

        footprint.MapPost("/requests/{request_id}/reject", ([FromRoute(Name = "request_id")] string requestId, FootprintDecisionBody? body, HttpContext http,
                FootprintLogic logic, CancellationToken ct) =>
                logic.Reject(IdOr404(requestId), OptionalIfMatch(http), body ?? new FootprintDecisionBody(), ct))
            .RequirePermission(Permissions.FootprintApprove)
            .WithName("rejectFootprintRequest")
            .WithSummary("Turn down a regulatory scope change")
            .WithDescription("Records `footprint.change_rejected`; scope items it asked for are declined. Errors: `four_eyes_violation` (409) for the requester; `invalid_transition` (409); `stale_write` (409); `not_found` (404).");

        footprint.MapPost("/requests/{request_id}/withdraw", ([FromRoute(Name = "request_id")] string requestId, HttpContext http, FootprintLogic logic, CancellationToken ct) =>
                logic.Withdraw(IdOr404(requestId), OptionalIfMatch(http), ct))
            .RequirePermission(Permissions.FootprintRequest)
            .WithName("withdrawFootprintRequest")
            .WithSummary("Withdraw a regulatory scope change you asked for")
            .WithDescription("Only the requester. Records `footprint.change_withdrawn`. Errors: `permission_denied` (403) for anyone else; `invalid_transition` (409); `stale_write` (409); `not_found` (404).");

        footprint.MapPost("/watching", (MarketWatchBody body, FootprintLogic logic, CancellationToken ct) => logic.Watch(body, ct))
            .RequirePermission(Permissions.FootprintRequest)
            .WithName("watchMarket")
            .WithSummary("Start watching a country we do not operate in")
            .WithDescription("Watching hides nothing and needs no approval. Records `markets.watch_added`. Errors: `unknown_key` (422); `not_a_country` (422); `already_watching` (409).");

        footprint.MapPost("/watching/remove", (MarketWatchBody body, FootprintLogic logic, CancellationToken ct) => logic.Unwatch(body, ct))
            .RequirePermission(Permissions.FootprintRequest)
            .WithName("unwatchMarket")
            .WithSummary("Stop watching a country")
            .WithDescription("Records `markets.watch_removed`. Errors: `unknown_key` (422); `not_a_country` (422); `not_found` (404) when it is not watched.");

        api.MapGet("/reference/jurisdictions", (TermsLogic logic, CancellationToken ct) => logic.Jurisdictions(ct))
            .RequirePerson()
            .WithTags("Taxonomy")
            .WithName("listJurisdictions")
            .WithSummary("See the jurisdictions the library covers")
            .WithDescription("Active jurisdictions in order, with parent and legal language, as a plain array. Any signed-in person.");

        var taggings = api.MapGroup("/taggings").WithTags("Taxonomy");

        taggings.MapPost("", (TaggingBody body, TaggingLogic logic, CancellationToken ct) => logic.Add(body, ct))
            .RequirePermission(Permissions.VocabManage)
            .WithName("tagRecord")
            .WithSummary("Put one of our tags on a record")
            .WithDescription("Records `taggings.added`. Errors: `unsupported_subject` (422); `unknown_key` (422) for an unknown or retired tag; `not_found` (404) for a record the caller cannot read.");

        taggings.MapPost("/remove", (TaggingBody body, TaggingLogic logic, CancellationToken ct) => logic.Remove(body, ct))
            .RequirePermission(Permissions.VocabManage)
            .WithName("untagRecord")
            .WithSummary("Take one of our tags off a record")
            .WithDescription("Records `taggings.removed`. Errors: `unsupported_subject` (422); `unknown_key` (422); `not_found` (404).");

        taggings.MapPost("/batch", (TaggingBatchBody body, bool? dryRun, TaggingLogic logic, CancellationToken ct) => logic.Batch(body, dryRun ?? false, ct))
            .RequirePermission(Permissions.VocabManage)
            .WithName("tagRecords")
            .WithSummary("Put one of our tags on many records at once")
            .WithDescription("Previews with `dryRun=true`; otherwise one write and one audit event, `taggings.batch_added`. Records the caller cannot read are skipped. Errors: `too_many_records` (422) above BULK_TAGGING_MAX_RECORDS; `unsupported_subject` (422); `unknown_key` (422).");
    }
}
