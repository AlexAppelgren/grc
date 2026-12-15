using System.ComponentModel.DataAnnotations;
using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Governance;

[Description("The credential a call came through.")]
public sealed record AgentAccessCredentialRef(
    [property: Description("The credential's id.")] Guid Id,
    [property: Description("Its name, the part of it safe to show.")] string KeyPrefix,
    [property: Description("service for a workload identity acting as the entry; personal for a person's token."), AllowedValues("service", "personal")] string Kind);

[Description("The entry's scope when the call was answered.")]
public sealed record AgentAccessCallScope(
    [property: Description("Whether the entry named departments or products, so answers were narrowed to their terms.")] bool Narrowed,
    [property: Description("The terms it was narrowed to, by dimension key, as term keys."), Component("AgentAccessCallFilters")] IReadOnlyDictionary<string, List<string>> Terms);

[Description("One call an agent access credential made: never its content, only keys.")]
public sealed record AgentAccessCallRow(
    [property: Description("The call's id.")] Guid Id,
    [property: Description("When it was answered.")] DateTime At,
    [property: Description("The credential.")] AgentAccessCredentialRef Credential,
    [property: Description("The member a personal token acts as, or null for a service credential."), Optional] NamedRef? Person,
    [property: Description("The operation called, at most 120 characters.")] string Tool,
    [property: Description("The query and path parameters by name; a value is kept only when it is a key, never typed text."), Component("AgentAccessCallFilters")] IReadOnlyDictionary<string, List<string>> Filters,
    [property: Description("How many records the answer carried, or null for a refusal or an empty answer."), Optional] int? RecordCount,
    [property: Description("The credential's scopes.")] IReadOnlyList<string> Scopes,
    [property: Description("The entry's scope.")] AgentAccessCallScope Scope,
    [property: Description("Server time in milliseconds.")] int DurationMs,
    [property: Description("The HTTP status answered.")] int Status);

/// <summary>
/// The fence and access log of an agent access credential (ACC-08, ACC-09): at most
/// AGENT_ACCESS_RATE_PER_MINUTE calls a minute (429 rate_limited, the first refusal of a window
/// in the security log), then one agent_access_call row per call, refused calls included,
/// written after the answer in a transaction of its own so a rolled-back call is still logged.
/// The row keeps names and keys, never content.
/// </summary>
public static partial class AccessLog
{
    private static readonly HashSet<string> TextParameters = ["q", "query", "text", "description", "topic", "question"];
    private static readonly HashSet<string> PagingParameters = ["limit", "offset"];

    /// <summary>Set on the request an MCP tool runs: the MCP request already spent the rate and writes the row.</summary>
    public const string ToolCall = "cw.agent_access_tool_call";

    /// <summary>A route's own word on its call (the MCP server's tool): the tool, its filters, its count and status.</summary>
    public const string NoteKey = "cw.agent_access_note";

    public sealed record Note(string Tool, IReadOnlyDictionary<string, List<string>> Filters, int? RecordCount, int Status);

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.:-]{0,79}$")]
    private static partial Regex KeyValue();

    public static async ValueTask<object?> Filter(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var http = ctx.HttpContext;
        if (http.Items.ContainsKey(ToolCall) || http.Items[typeof(Caller)] is not Caller { AgentAccessId: not null, MachineId: { } machineId } caller)
            return await next(ctx);
        var services = http.RequestServices;
        var settings = services.GetRequiredService<GovernanceSettings>();
        var clock = services.GetRequiredService<TimeProvider>();
        var started = Stopwatch.GetTimestamp();
        var windowStart = clock.GetUtcNow().UtcDateTime.AddMinutes(-1);
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            if (await db.AgentAccessCalls.CountAsync(c => c.MachinePrincipalId == machineId && c.At > windowStart, http.RequestAborted)
                >= settings.AgentAccessRatePerMinute)
            {
                if (!await db.LoginEvents.AnyAsync(e => e.MachinePrincipalId == machineId && e.Event == "credential_rate_limited" && e.OccurredAt > windowStart, http.RequestAborted))
                {
                    db.LoginEvents.Add(new LoginEvent
                    {
                        OccurredAt = clock.GetUtcNow().UtcDateTime, Email = "", Method = "workload", Event = "credential_rate_limited",
                        Success = false, FailureReason = $"over {settings.AgentAccessRatePerMinute} a minute", UserAgent = "",
                        MachinePrincipalId = machineId,
                    });
                    await db.SaveChangesAsync(http.RequestAborted);
                }
                throw Problems.Of("rate_limited", "This credential has made too many calls in the last minute. Try again shortly.");
            }
        }
        object? result = null;
        var status = StatusCodes.Status500InternalServerError;
        try
        {
            result = await next(ctx);
            status = result is IStatusCodeHttpResult { StatusCode: { } code } ? code : StatusCodes.Status200OK;
            return result;
        }
        catch (ProblemException problem)
        {
            status = problem.Status;
            throw;
        }
        finally
        {
            await Write(http, caller, machineId, status, status < 300 ? Count(result) : null,
                (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds, clock);
        }
    }

    private static async Task Write(HttpContext http, Caller caller, Guid machineId, int status, int? count, int durationMs, TimeProvider clock)
    {
        var filters = FiltersOf(http);
        var tool = http.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? "unmatched";
        if (http.Items[NoteKey] is Note note)
        {
            tool = note.Tool;
            foreach (var (name, values) in note.Filters) filters[name] = values;
            (count, status) = (note.RecordCount, note.Status);
        }
        await using var scope = http.RequestServices.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var (narrowed, terms) = await Scope(db, caller.AgentAccessId!.Value, CancellationToken.None);
        db.AgentAccessCalls.Add(new AgentAccessCall
        {
            Id = Guid.CreateVersion7(), Tool = tool.Length > 120 ? tool[..120] : tool, Filters = JsonSerializer.Serialize(filters),
            RecordCount = count, Scopes = caller.Scopes.Order(StringComparer.Ordinal).ToList(), ScopeNarrowed = narrowed,
            ScopeTerms = JsonSerializer.Serialize(terms), DurationMs = durationMs, Status = (short)status, At = clock.GetUtcNow().UtcDateTime,
            AgentAccessId = caller.AgentAccessId, MachinePrincipalId = machineId,
        });
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private sealed record EntryScope(bool Narrowed, Guid[] Terms);

    /// <summary>The entry's scope as the register reads it (taxonomy_entry_scope), as dimension and term keys.</summary>
    public static async Task<(bool Narrowed, SortedDictionary<string, List<string>> Terms)> Scope(AppDb db, Guid entryId, CancellationToken ct)
    {
        var scope = await db.Database.SqlQuery<EntryScope>(
            $"""SELECT narrowed AS "Narrowed", terms AS "Terms" FROM taxonomy_entry_scope({entryId})""").SingleAsync(ct);
        var keys = await db.TaxonomyTerms.Where(t => scope.Terms.Contains(t.Id)).Select(t => new { Dimension = t.Dimension.Key, t.Key }).ToListAsync(ct);
        var terms = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var group in keys.GroupBy(k => k.Dimension))
            terms[group.Key] = group.Select(k => k.Key).Distinct().Order(StringComparer.Ordinal).ToList();
        return (scope.Narrowed, terms);
    }

    /// <summary>The query's and the path's parameters by name, a value only when it is a key; paging is not a filter.</summary>
    public static SortedDictionary<string, List<string>> FiltersOf(HttpContext http)
    {
        var filters = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (name, values) in http.Request.Query)
            if (!PagingParameters.Contains(name)) filters[name] = Kept(name, values.Select(v => v ?? ""));
        foreach (var (name, value) in http.Request.RouteValues)
            filters[name] = Kept(name, [Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""]);
        return filters;
    }

    public static List<string> Kept(string name, IEnumerable<string> values) =>
        TextParameters.Contains(name) ? [] : values.Where(v => KeyValue().IsMatch(v)).Distinct().Order(StringComparer.Ordinal).ToList();

    /// <summary>How many records an answer carried: a page's items, a list's length, or one record.</summary>
    private static int? Count(object? result)
    {
        if (result is IValueHttpResult valued) result = valued.Value;
        return result switch
        {
            null or IResult => null,
            _ when result.GetType().GetProperty("Items")?.GetValue(result) is ICollection items => items.Count,
            ICollection list => list.Count,
            _ => 1,
        };
    }
}
