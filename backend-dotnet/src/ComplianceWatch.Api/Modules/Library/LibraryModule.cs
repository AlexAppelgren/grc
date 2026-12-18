using System.Diagnostics.CodeAnalysis;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.AspNetCore.Mvc;

namespace ComplianceWatch.Modules.Library;

/// <summary>
/// The shared library's reads and its one write, the re-verification stamp. Every read takes a
/// person holding library.read or a machine holding the scope library:read; one gate cannot
/// say both, so the read gate lives in <see cref="LibraryCore.Reader"/>.
/// </summary>
public sealed class LibraryModule : IModule
{
    private const string ReadGate = "A read: it changes nothing and writes no audit row. It takes a person holding `library.read` or a machine credential holding the scope `library:read`; "
        + "otherwise 401 `unauthenticated` or 403 `permission_denied`.";

    private const string Hidden = " A record the caller may not read answers the same 404 `not_found` as an id that names nothing, so no id can be probed for.";

    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => LibrarySettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<LibraryCore>();
        services.AddScoped<ObligationLogic>();
        services.AddScoped<InstrumentLogic>();
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var group = api.MapGroup("").WithTags("Library");

        group.MapGet("/reference/languages", (InstrumentLogic logic, CancellationToken ct) => logic.Languages(ct))
            .RequirePerson()
            .WithName("listLanguages")
            .WithSummary("List the languages a record can be read in")
            .WithDescription("Every active content language as key, a null kind and its own name, in key order: what fills a language picker. Any signed-in person may read it, because a person has to choose a language before reading anything else. Errors: `unauthenticated` (401) without a session.");

        group.MapGet("/obligations", (string? instrument, string? dutyType, string[]? term, string[]? tag, string[]? tenantTag, string[]? jurisdiction, string? q, string? asOf,
                    [AllowedValues("in", "all", "watched"), DefaultValue("in")] string? footprint, [AllowedValues("applies", "not_applicable", "under_assessment")] string? applicability, string? complianceStatus, string? owner, string? ownerTeam, string? outsideFootprint,
                    int? limit, int? offset, ObligationLogic logic, Settings settings, CancellationToken ct) =>
                logic.List(new ObligationFilters(instrument, dutyType, term, tag, tenantTag, jurisdiction, q, asOf, footprint, applicability, complianceStatus, owner, ownerTeam, outsideFootprint),
                    Paging.Validate(settings, limit, offset), ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("listObligations")
            .WithSummary("Browse the duties the bank has to keep")
            .WithDescription("The obligations inventory as it stood on a date, inside the organisation's footprint unless footprint is all or watched, narrowed by instrument, duty type, jurisdictions, scope terms (dimension:key), library tags, the organisation's own tags, a phrase or the register overlay (applicability, complianceStatus, owner, ownerTeam). "
                + ReadGate + " The register overlay and its filters need `register.read` as well (403 `permission_denied`); an agent access credential reads inside the footprint only (422 `unknown_filter`) and narrows by the organisation's layer only where its reach is on (403 `tenant_reach_off`). "
                + "Errors: `validation_error` (422) for a malformed value, `unknown_key` (422) for a key that names nothing, `retired` (422) for outsideFootprint.");

        group.MapGet("/obligations/{obligation_id}", ([FromRoute(Name = "obligation_id")] string obligationId, string? asOf, ObligationLogic logic, CancellationToken ct) =>
                logic.Get(obligationId, asOf, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("getObligation")
            .WithSummary("Read one duty")
            .WithDescription("One obligation by its UUID or its stable key (letters, digits, hyphens and underscores, at most 120 characters), with the version in force on asOf (today by default), its versions, scope, footprint verdict, cited provisions, related duties, provenance and, where the caller may read it, the register overlay. "
                + ReadGate + Hidden + " Errors: `validation_error` (422) for a malformed address or date.");

        group.MapGet("/obligations/{obligation_id}/diff", ([FromRoute(Name = "obligation_id")] string obligationId, [FromQuery(Name = "from"), AllowNull] int? fromVersion,
                    [FromQuery(Name = "to"), AllowNull] int? toVersion, string? lang, ObligationLogic logic, CancellationToken ct) =>
                logic.Diff(obligationId, fromVersion, toVersion, lang, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("getObligationDiff")
            .WithSummary("See what changed between two versions of a duty")
            .WithDescription("Sentence by sentence, between two versions of an obligation's summary (by default the latest against the one before it), in lang if both hold it, else the reader's languages. "
                + ReadGate + Hidden + " Errors: `validation_error` (422) when there are not two versions or no common language; `unknown_key` (422) for a version number the duty does not have.");

        group.MapGet("/obligations/{obligation_id}/sources", ([FromRoute(Name = "obligation_id")] string obligationId, ObligationLogic logic, CancellationToken ct) =>
                logic.Sources(obligationId, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("getRecordSources")
            .WithSummary("See which public pages an obligation was taken from")
            .WithDescription("The citations behind the version in force today: which field each backs, the page it came from, the hash of that page and when it was read. A record with no field-level citation is a 200 with empty items. "
                + ReadGate + Hidden);

        group.MapPost("/obligations/{obligation_id}/verifications", async ([FromRoute(Name = "obligation_id")] string obligationId, ReverificationBody body, ObligationLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Reverify(obligationId, body, ct)))
            .RequirePermission(Permissions.ProposalsReview)
            .RequireStepUp()
            .WithName("reverifyObligation")
            .WithSummary("Record that you checked an obligation against its source")
            .WithDescription("Files a verification of a shared obligation against its source: no_change also moves the record's last-verified stamp to now and to you, change_found and source_unavailable only file the row. It changes no text, date, scope or version, and writes an audit row. "
                + "Takes `proposals.review` and a fresh step-up. Errors: `permission_denied` (403), `step_up_required` (403), `not_found` (404) for an id that names no shared obligation, `unknown_key` (422) for an unknown outcome, `validation_error` (422) for a note that is too long.");

        group.MapGet("/instruments", (string? instrument, string? regime, string? q, string[]? jurisdiction, [AllowedValues("in", "all", "watched"), DefaultValue("in")] string? footprint, string? outsideFootprint,
                    string? dutyType, string[]? term, string[]? tenantTag, [AllowedValues("applies", "not_applicable", "under_assessment")] string? applicability, string? complianceStatus, string? owner, string? ownerTeam,
                    int? limit, int? offset, InstrumentLogic logic, Settings settings, CancellationToken ct) =>
                logic.List(instrument, regime, q, jurisdiction,
                    new ObligationFilters(null, dutyType, term, null, tenantTag, null, null, null, footprint, applicability, complianceStatus, owner, ownerTeam, outsideFootprint),
                    Paging.Validate(settings, limit, offset), ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("listInstruments")
            .WithSummary("Browse the laws and rules behind the duties")
            .WithDescription("The instruments inside the organisation's footprint unless footprint is all or watched, narrowed by one instrument's stable key (instrument), by regime term key, by any number of jurisdiction keys "
                + "or by a phrase of at most 200 characters matching the official reference, short name or a title, in stable key order. "
                + "The obligation filters of GET /obligations (dutyType, term, tenantTag, applicability, complianceStatus, owner and ownerTeam, each read and refused exactly as there) "
                + "keep only the instruments with at least one obligation they let through; without any of them an instrument is listed whether it has obligations or not. "
                + "Each row says how many of its obligations GET /obligations lists for the same footprint value and filters (obligationCount), and counts its obligations in the library and in the scope, "
                + "and, for a reader of the register, those in the scope not yet decided and the open gaps on them (counts), all in a fixed number of queries for the page. "
                + "To search the obligations too, without the phrase in the address, use POST /instruments/search. "
                + ReadGate + " An agent access credential reads inside the footprint only (422 `unknown_filter`). Errors: `validation_error` (422) for a malformed value, `retired` (422) for outsideFootprint, "
                + "`unknown_key` (422) for a term or tag that is not one, `permission_denied` (403) for a register filter without register.read.");

        group.MapPost("/instruments/search", (InstrumentSearchRequest body, InstrumentLogic logic, Settings settings, CancellationToken ct) =>
                logic.Search(body, Paging.Validate(settings, body.Limit, body.Offset), ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("searchInstruments")
            .WithSummary("Find the laws and rules, and the duties under them, by a phrase")
            .WithDescription("The page GET /instruments answers for the same filters, with the phrase q also run through the hybrid search of POST /search over obligations, "
                + "as the obligations stood on asOf (the organisation's today when absent), in the organisation's language. The phrase travels in the body, never in an address, so no request log holds it; it reaches text search and the embedder only. "
                + "An instrument is listed when q is part of its official reference, short name or a title (foundByName), or when the search found one of its obligations that every filter lets through; "
                + "the instruments of the obligations found come first, the one of the best match first, each with those obligations best first (matches), and the page says whether they are every match there is (matchesComplete). "
                + "For example, {\"q\": \"default nudges\", \"footprint\": \"all\"} lists the FCA's Consumer Duty first with its twelve duties about default nudges, and matchesComplete true. "
                + "Every filter is read and refused before the search runs, so a refused request spends no search and no model call; then one search and at most one model call for the page, never one per row. "
                + "It falls under the hybrid search's budget of 800 ms, not the 250 ms of a plain read. A read: it changes nothing and writes no audit row. "
                + "It takes a person holding `library.read` and `search.use`, or a machine credential holding the scopes `library:read` and `search:read`; at most SEARCH_RATE_PER_USER_PER_MINUTE (60) searches a minute, shared with POST /search. "
                + "An agent access credential searches inside the footprint only (422 `unknown_filter`). Errors: `validation_error` (422) for a missing or malformed value, q included, "
                + "`unknown_key` (422) for a term or tag that is not one, `permission_denied` (403) without search.use or for a register filter without register.read, `scope_missing` (403) without search:read, "
                + "`rate_limited` (429).");

        group.MapGet("/instruments/{instrument_id}", ([FromRoute(Name = "instrument_id")] string instrumentId, InstrumentLogic logic, CancellationToken ct) =>
                logic.Get(instrumentId, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("getInstrument")
            .WithSummary("Read one law or rule")
            .WithDescription("One instrument as its card reads it: identity, dates, lineage both ways, what it implements and what implements it, its re-verification stamp and how many duties it carries, in scope and waiting for review. "
                + ReadGate + Hidden + " Errors: `validation_error` (422) for an id that is not a UUID.");

        group.MapGet("/instruments/{instrument_id}/provisions", ([FromRoute(Name = "instrument_id")] string instrumentId, string? asOf, InstrumentLogic logic, CancellationToken ct) =>
                logic.Tree(instrumentId, asOf, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("listInstrumentProvisions")
            .WithSummary("Read a law's provisions as a tree")
            .WithDescription("The verbatim provision tree of one instrument, each node with every version, the one in force on asOf (today by default), its text in the reader's language and every language it holds, and the duties citing it. "
                + ReadGate + Hidden + " Errors: `validation_error` (422) for a malformed id or date.");

        group.MapGet("/provisions/{provision_id}/diff", ([FromRoute(Name = "provision_id")] string provisionId, [FromQuery(Name = "from"), AllowNull] int? fromVersion,
                    [FromQuery(Name = "to"), AllowNull] int? toVersion, string? lang, InstrumentLogic logic, CancellationToken ct) =>
                logic.Diff(provisionId, fromVersion, toVersion, lang, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("getProvisionDiff")
            .WithSummary("See what changed in a provision's text")
            .WithDescription("Sentence by sentence, between two versions of a provision's text (by default the latest against the one before it), in lang if both hold it, else the reader's languages. "
                + ReadGate + Hidden + " Errors: `validation_error` (422) when there are not two versions or no common language; `unknown_key` (422) for a version number the provision does not have.");

        group.MapGet("/authorities", (InstrumentLogic logic, CancellationToken ct) => logic.Authorities(ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("listAuthorities")
            .WithSummary("List the authorities that issue the rules we watch")
            .WithDescription("Every issuing authority with its jurisdiction, ordered by key. " + ReadGate);
    }
}
