using System.Diagnostics.CodeAnalysis;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace ComplianceWatch.Modules.Watch;

/// <summary>
/// The watch feed and its sources (WAT-01 to WAT-06), and the home reads built on it: the
/// briefing, the roadmap, the upcoming list and the calendar subscription (HOM-02 to HOM-04).
/// Agents write through machine principals; an Idempotency-Key header is accepted and the
/// writes are idempotent by their data (stable key, document address, event label).
/// </summary>
public sealed class WatchModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddSingleton(sp => WatchSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<SourcesLogic>();
        services.AddScoped<ReadingLogic>();
        services.AddScoped<ChangesLogic>();
        services.AddScoped<HomeLogic>();
        services.AddScoped<CalendarLogic>();
        services.AddScoped<Platform.Jobs.IScheduledJob, BriefingJob>();
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        MapSources(api.MapGroup("").WithTags("Watch"));
        MapChanges(api.MapGroup("").WithTags("Watch"));
        MapHome(api.MapGroup("").WithTags("Home"));
    }

    private static void MapSources(RouteGroupBuilder g)
    {
        g.MapGet("/sources", (SourcesLogic logic, CancellationToken ct) => logic.List(ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("listSources")
            .WithSummary("List the watched sources")
            .WithDescription("Every source the agents watch, by name, with its last check. A person with `watch.read` or `sources.manage`, or an agent credential with `library:read`. Errors: `permission_denied` (403) for a person without either permission or an agent access credential, `scope_missing` (403) for a credential without `library:read`.");

        g.MapGet("/sources/coverage", (SourcesLogic logic, CancellationToken ct) => logic.Coverage(ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("getSourceCoverage")
            .WithSummary("See which sources are overdue")
            .WithDescription("Each active source with its last sweep, last success and whether it is overdue (SOURCE_STALE_AFTER_CHECKS sweeps missed plus SOURCE_STALE_GRACE_HOURS). Same readers and errors as `listSources`.");

        g.MapPost("/sources", async (WatchSourceInput body, SourcesLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Create(body, ct)))
            .RequirePermission(Permissions.SourcesManage)
            .WithName("createSource")
            .WithSummary("Register a source")
            .WithDescription("Adds a source to the registry, audited. A standards body or a standards publisher's host starts inactive. Errors: `validation_error` (422) for a bad field, `unknown_key` (422) for an unknown kind or authority, `duplicate_key` (409) for a name already registered.");

        g.MapPatch("/sources/{sourceId:guid}", (Guid sourceId, WatchSourcePatch body, SourcesLogic logic, CancellationToken ct) =>
                logic.Update(sourceId, body, ct))
            .RequirePermission(Permissions.SourcesManage)
            .WithName("updateSource")
            .WithSummary("Change a source")
            .WithDescription("Changes a source's address, check frequency or whether it is active, audited with before and after. Errors: `not_found` (404), `validation_error` (422), including activating a standards publisher's host.");

        g.MapPost("/agent-runs/{runId:guid}/source-checks", async (Guid runId, WatchSourceCheckInput body, SourcesLogic logic, CancellationToken ct) =>
            {
                await logic.RecordCheck(runId, body, ct);
                return TypedResults.NoContent();
            })
            .RequireScope(Permissions.Scopes.SourcesWrite)
            .WithName("recordSourceCheck")
            .WithSummary("Log a source check")
            .WithDescription("An agent logs one sweep or re-check of a source inside its own open run, audited. A re-check counts against WATCH_RUN_MAX_RECHECKS. Errors: `run_not_open` (409/422) for a run that is not the caller's open run, `not_found` (404), `unknown_source` and `source_inactive` (422), `run_budget_exhausted` (422), `validation_error` (422).");
    }

    private static void MapChanges(RouteGroupBuilder g)
    {
        g.MapGet("/changes", (HttpContext http, ReadingLogic logic, Settings settings, int? limit, int? offset, [AllowedValues("all", "new", "assigned", "assessing", "implementing", "signoff", "closed", "dismissed"), DefaultValue("all")] string? tab, [AllowedValues("active", "superseded", "withdrawn")] string? status,
                string? urgency, [FromQuery] Guid[]? termId, string? changeType, Guid? ownerId, string? inFootprint, [AllowedValues("in", "all", "watched"), DefaultValue("in")] string? footprint, DateOnly? week,
                [AllowNull] bool? unconfirmedSoWhat, string? q, CancellationToken ct) =>
            {
                if (http.Request.Query.ContainsKey("inFootprint"))
                    throw Problems.Invalid("inFootprint", "not_accepted", "inFootprint is not accepted: send footprint=in, all or watched.");
                return logic.List(new WatchChangeQuery(tab ?? "all", status, urgency, termId ?? [], changeType, ownerId, footprint ?? "in", week,
                    unconfirmedSoWhat, q), Paging.Validate(settings, limit, offset), ct);
            })
            .RequirePermission(Permissions.WatchRead)
            .WithName("listChanges")
            .WithSummary("Read the watch feed")
            .WithDescription("Regulatory changes newest dated first with the organisation's case on each, filtered by tab, status, urgency, terms, change type, owner, footprint (in, all or watched), ISO week, unconfirmed So what, and text. inFootprint says a change deserves attention, never that it applies. Errors: `validation_error` (422) for a bad filter, including any `inFootprint`.");

        g.MapPost("/changes", async Task<Results<Ok<WatchChange>, Created<WatchChange>>> (WatchChangeInput body, ChangesLogic logic, CancellationToken ct) =>
            {
                var (created, change) = await logic.Register(body, ct);
                return created ? TypedResults.Created((string?)null, change) : TypedResults.Ok(change);
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("createChange")
            .WithSummary("Register a change")
            .WithDescription("An agent with `changes:write` inside its open run, or a person with `proposals.review`, files a regulatory change; a known stable key merges into the existing one (200) rather than creating (201). Fetched content is screened and flagged: each document's `riskFlags` holds what the run reported, what the screen finds in the change's title and summary and in the page's headline, and, " +
                             "for an agent, what the source gateway's screen found on a page fetched under the run named in `agentRunId` at the document's `url`, at `sourceUrl` or at an event's `sourceUrl`, whatever the agent reported: the app reads its own fetch rows. " +
                             "Addresses are compared as the gateway stores them (https, lower-case host, no port, no fragment), against the address a fetch asked for and the address it ended at after redirects. " +
                             "A flagged change filed with no document keeps its flags on a document for `sourceUrl`, and on a merge a page the change already carries gains the flags the new sighting brings. An agent never confirms a change with a flagged page. Errors: `scope_missing`, `permission_denied`, `read_only_credential` (403), `run_not_open`, `run_budget_exhausted`, `unknown_key`, `regime_required`, `standard_term_only_on_standards`, `jurisdiction_term_mirrored`, `validation_error` (422).");

        g.MapGet("/changes/{changeId:guid}", (Guid changeId, ReadingLogic logic, CancellationToken ct) => logic.Get(changeId, ct))
            .RequirePermission(Permissions.WatchRead)
            .WithName("getChange")
            .WithSummary("Read one change")
            .WithDescription("The change with its documents, events, provenance, linked obligations and the organisation's case with its allowed moves. Errors: `not_found` (404).");

        g.MapPatch("/changes/{changeId:guid}", (Guid changeId, WatchChangePatch body, ChangesLogic logic, CancellationToken ct) => logic.UpdateFacts(changeId, body, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("updateChange")
            .WithSummary("Correct a change's facts")
            .WithDescription("An agent with `changes:write` or a person with `proposals.review` corrects the facts. Overturning a confirmed fact needs a person with a fresh step-up. Errors: `not_found` (404), `step_up_required`, `scope_missing`, `permission_denied`, `read_only_credential` (403), `confirmed_fact`, `editor_only_field`, `unknown_key`, `validation_error` (422).");

        g.MapPost("/changes/{changeId:guid}/confirmation", (Guid changeId, WatchCurationConfirmInput body, ChangesLogic logic, CancellationToken ct) =>
                logic.Confirm(changeId, body, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("confirmChangeCuration")
            .WithSummary("Confirm a change's curation")
            .WithDescription("A second principal confirms the suggested type, flags, terms and obligation links: a person with `proposals.review` and a fresh step-up, or a different agent with `proposals:review`; never the suggester. Errors: `not_found` (404), `step_up_required`, `scope_missing`, `agent_not_bound`, `permission_denied` (403), `own_suggestion`, `same_agent`, `risk_flagged` (409), `validation_error` (422).");

        g.MapPost("/changes/{changeId:guid}/documents", async (Guid changeId, WatchChangeDocumentInput body, ChangesLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.AddDocument(changeId, body, ct)))
            .RequireScope(Permissions.Scopes.ChangesWrite)
            .WithName("addChangeDocument")
            .WithSummary("Attach a document to a change")
            .WithDescription("An agent attaches a fetched document; the same address again is a replay and changes nothing. Its `riskFlags` holds what the run reported, what the screen finds in the change's title and summary and in the page's headline, and what the source gateway's screen found on a page at this address. " +
                             "The route names no run, so the pages are those this machine principal asked the gateway for within FETCH_RETENTION_DAYS (90 unless configured), compared as the gateway stores an address (https, lower-case host, no port, no fragment) against the address a fetch asked for and the address it ended at. Errors: `not_found` (404), `validation_error` (422), including a second primary document.");

        g.MapPost("/changes/{changeId:guid}/events", async (Guid changeId, WatchChangeEventInput body, ChangesLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.AddEvent(changeId, body, ct)))
            .Ungated(UngatedReason.InLogic)
            .WithName("addChangeEvent")
            .WithSummary("Add a dated event")
            .WithDescription("Adds a dated step to a change's timeline; the same label and date again is a replay. Same writers as `updateChange`. Errors: `not_found` (404), `duplicate_key` (409), `scope_missing`, `permission_denied`, `read_only_credential` (403), `validation_error` (422).");

        g.MapPatch("/changes/{changeId:guid}/events/{eventId:guid}", (Guid changeId, Guid eventId, WatchChangeEventInput body, ChangesLogic logic, CancellationToken ct) =>
                logic.UpdateEvent(changeId, eventId, body, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("updateChangeEvent")
            .WithSummary("Correct a dated event")
            .WithDescription("Corrects one event of this change. Same writers as `updateChange`. Errors: `not_found` (404), also for another change's event, `scope_missing`, `permission_denied`, `read_only_credential` (403), `validation_error` (422).");

        g.MapPut("/changes/{changeId:guid}/obligations", (Guid changeId, IReadOnlyList<WatchObligationLinkInput> body, ChangesLogic logic, CancellationToken ct) =>
                logic.SetLinks(changeId, body, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("replaceChangeObligations")
            .WithSummary("Replace a change's obligation links")
            .WithDescription("Replaces the suggested obligation links; removing a confirmed one needs a person with a fresh step-up. Same writers as `updateChange`. Errors: `not_found` (404), `step_up_required`, `scope_missing`, `permission_denied`, `read_only_credential` (403), `confirmed_fact`, `unknown_key`, `validation_error` (422).");

        g.MapGet("/console/changes", (ReadingLogic logic, Settings settings, int? limit, int? offset, [AllowedValues("false", "all"), DefaultValue("false")] string? confirmed, Guid? authorityId, string? q, CancellationToken ct) =>
                logic.Console(confirmed ?? "false", authorityId, q, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.ProposalsReview)
            .WithName("listConsoleChanges")
            .WithSummary("Work the library team's change queue")
            .WithDescription("Changes with unconfirmed curation (confirmed=false, the default) or all of them, by authority and text. Errors: `validation_error` (422) for a bad filter.");

        g.MapGet("/obligations/{obligationId:guid}/changes", (Guid obligationId, ReadingLogic logic, Settings settings, int? limit, int? offset, CancellationToken ct) =>
                logic.ObligationChanges(obligationId, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.WatchRead)
            .WithName("listObligationChanges")
            .WithSummary("List the changes touching an obligation")
            .WithDescription("The changes linked to one obligation, confirmed links first, with how many still have open work: open work, never non-compliance. Errors: `not_found` (404).");
    }

    private static void MapHome(RouteGroupBuilder g)
    {
        g.MapGet("/briefings/current", (HomeLogic logic, CancellationToken ct) => logic.CurrentBriefing(ct))
            .RequirePermission(Permissions.WatchRead)
            .WithName("getCurrentBriefing")
            .WithSummary("Read this week's briefing")
            .WithDescription("The running week, computed live: the in-footprint changes first seen this week with open cases, most urgent first, the lead, and what is coming up. An unconfirmed So what is an AI draft. emailSentAt is null.");

        g.MapGet("/briefings/{week_start}", ([FromRoute(Name = "week_start")] DateOnly weekStart, HomeLogic logic, CancellationToken ct) => logic.Briefing(weekStart, ct))
            .RequirePermission(Permissions.WatchRead)
            .WithName("getBriefing")
            .WithSummary("Read a past week's briefing")
            .WithDescription("The stored briefing of the week starting on this Monday, the cases in the order the mail named them. Errors: `not_found` (404) for any other weekday and for a week never sent.");

        g.MapGet("/roadmap", (HomeLogic logic, [AllowedValues("all", "regulatory", "internal"), DefaultValue("all")] string? kind, DateOnly? from, DateOnly? to, CancellationToken ct) =>
                logic.Roadmap(kind ?? "all", from, to, ct))
            .RequirePermission(Permissions.RoadmapRead)
            .WithName("getRoadmap")
            .WithSummary("Read the roadmap")
            .WithDescription("Every dated change with open in-scope work and the organisation's own deadlines from today (or from) to to, earliest first, with the quarters they fall in. Register deadlines need `register.read`, case deadlines `cases.read`. Errors: `validation_error` (422) for an unknown kind.");

        g.MapGet("/upcoming", (HomeLogic logic, Settings settings, int? limit, int? offset, CancellationToken ct) =>
                logic.Upcoming(Paging.Validate(settings, limit, offset), ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("listUpcoming")
            .WithSummary("List the dates ahead")
            .WithDescription("Every active library change with a key date still ahead, earliest first; library facts only. A person with `roadmap.read`, or an agent credential with `upcoming:read`; an agent access credential reads its footprint and entry scope only. Errors: `permission_denied`, `scope_missing` (403), `validation_error` (422) for bad paging.");

        g.MapGet("/calendar-feeds", (CalendarLogic logic, CancellationToken ct) => logic.List(ct))
            .RequirePermission(Permissions.RoadmapRead)
            .WithName("listCalendarFeeds")
            .WithSummary("List your calendar subscriptions")
            .WithDescription("The caller's working subscriptions and the newest CALENDAR_FEED_REVOKED_SHOWN stopped ones. An address is never shown again after creation. Idle ones are stopped first.");

        g.MapPost("/calendar-feeds", async (HomeCalendarFeedInput body, HttpContext http, CalendarLogic logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Create(http, ct)))
            .RequirePermission(Permissions.RoadmapRead)
            .WithName("createCalendarFeed")
            .WithSummary("Subscribe a calendar to the roadmap")
            .WithDescription("Mints a .ics address carrying a secret token, shown only in this answer, for download or a calendar client on the internal network. Needs a fresh step-up with Entra ID; an ordinary sign-in is not enough. At most CALENDAR_FEEDS_PER_USER working subscriptions. Errors: `step_up_required` (403), `feed_limit_reached` (422), `bad_request` (400) for an unknown field.");

        g.MapDelete("/calendar-feeds/{feed_id:guid}", async ([FromRoute(Name = "feed_id")] Guid feedId, CalendarLogic logic, CancellationToken ct) =>
            {
                await logic.Revoke(feedId, ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(Permissions.RoadmapRead)
            .WithName("revokeCalendarFeed")
            .WithSummary("Stop a calendar subscription")
            .WithDescription("Stops one of the caller's own subscriptions at once, audited; stopping one already stopped succeeds. Errors: `not_found` (404), also for another person's.");

        g.MapGet("/calendar/feed.ics", async (string token, HttpContext http, CalendarLogic logic, CancellationToken ct) =>
            {
                var document = await logic.Ics(token, ct);
                http.Response.Headers.CacheControl = "private, no-store";
                return TypedResults.Text(document, "text/calendar; charset=utf-8");
            })
            .Ungated(UngatedReason.Public)
            .Produces<string>(StatusCodes.Status200OK, "text/calendar")
            .WithName("getCalendarIcs")
            .WithSummary("Fetch a calendar subscription")
            .WithDescription("The roadmap's day-precise regulatory dates as iCalendar, library facts only. The token in the query, at most 128 characters, is the whole credential. Errors: `not_found` (404), the same for unknown, malformed, revoked and expired tokens and for an owner who left or lost `roadmap.read`; `rate_limited` (429) past CALENDAR_FEED_RATE_PER_MINUTE.");
    }
}
