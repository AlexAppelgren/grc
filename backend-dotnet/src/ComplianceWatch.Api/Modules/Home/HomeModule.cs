using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Collab;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using ComplianceWatch.Modules.Watch;

namespace ComplianceWatch.Modules.Home;

/// <summary>
/// Today and My work (home/api.py; HOM-01, HOM-05). The briefing, roadmap, upcoming and calendar
/// routes of the same tag are the Watch module's.
/// </summary>
public sealed class HomeModule : IModule
{
    private static readonly string[] Scopes = ["mine", "unit"];
    private static readonly string[] Buckets = ["overdue", "due_soon", "aware", "open"];

    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => HomeSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<MyWorkLogic>();
        services.AddScoped<RoadmapLogic>();
        services.AddScoped<TodayLogic>();
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var home = api.MapGroup("").WithTags("Home");

        home.MapGet("/home", (Caller caller, TodayLogic logic, CancellationToken ct) => logic.Today(caller, ct))
            .RequirePermission("roadmap.read")
            .WithName("getHome")
            .WithSummary("Read the timeline home")
            .WithDescription("Everything Today shows in one call: the date, the next roadmap items and their total, the week's lead change, the source panel and the standing panel. A panel the caller's role cannot read is null: `lead`, `briefingCount` and `sources` need `watch.read`, `standing` and the register's deadlines need `register.read`, the case workflow's deadlines need `cases.read`. Errors: `unauthenticated` (401), `permission_denied` (403) without `roadmap.read`.");

        home.MapGet("/me/work", ([AllowedValues("mine", "unit"), DefaultValue("mine")] string? scope, Guid? unit, [AllowedValues("overdue", "due_soon", "aware", "open")] string? bucket, int? limit, int? offset, Caller caller, MyWorkLogic logic, Settings settings, CancellationToken ct) =>
            {
                scope ??= "mine";
                if (!Scopes.Contains(scope)) throw Problems.Invalid("scope", "validation_error", "Choose mine or unit.");
                if ((scope == "unit") != (unit is not null)) throw Problems.Invalid("unit", "validation_error", "Name a unit with scope=unit, and only then.");
                if (bucket is not null && !Buckets.Contains(bucket)) throw Problems.Invalid("bucket", "validation_error", "Choose overdue, due_soon, aware or open.");
                return logic.Read(WorkReader.Of(caller), scope, unit, bucket, Paging.Validate(settings, limit, offset), ct);
            })
            .RequirePerson()
            .WithName("getMyWork")
            .WithSummary("See what you answer for")
            .WithDescription("What the caller, or with `scope=unit` a department and every unit below it, owns or takes part in, in four sections: overdue, due within MY_WORK_DUE_SOON_DAYS, changed lately (within MY_WORK_AWARE_DAYS) and the rest, with a count per section. Register rows need `register.read`, case rows `cases.read`; a kind left out is named in `permissionLimited`. Paged by `limit` (20 by default, 100 at most) and `offset`. Errors: `unauthenticated` (401), `not_found` (404) for an unknown unit, `validation_error` (422).");
    }
}
