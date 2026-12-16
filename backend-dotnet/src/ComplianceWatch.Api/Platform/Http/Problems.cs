using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.WebUtilities;

namespace ComplianceWatch.Platform.Http;

/// <summary>One field a request got wrong, for the `errors` list of a 422. `Count` is set where the refusal counts something per field, so the client reads a number and never the sentence.</summary>
public sealed record FieldError(string Field, string Code, string Detail, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Count = null);

/// <summary>
/// RFC 9457 problem details with a `code` (playbook 4.4). Logic throws it with user-facing
/// text; the client branches on `code`, never on `detail`. No trace leaves the server.
/// </summary>
public sealed class ProblemException(int status, string code, string detail) : Exception(detail)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string Detail { get; } = detail;
    public string? RequiredPermission { get; init; }
    public string? StepUpUrl { get; init; }
    public IReadOnlyList<FieldError> Errors { get; init; } = [];
    /// <summary>Members a refusal carries beside its code, such as a duplicate's `candidates` or a value's `usageCount`. Ids and keys only, never tenant content.</summary>
    public IReadOnlyDictionary<string, object?>? Extra { get; init; }
}

public static class Problems
{
    public const string ContentType = "application/problem+json";

    /// <summary>The status every code answers with, so a code never means two statuses. Unlisted codes are 422.</summary>
    public static readonly IReadOnlyDictionary<string, int> StatusByCode = new Dictionary<string, int>
    {
        ["not_found"] = 404,
        ["unauthenticated"] = 401,
        ["forbidden"] = 403,
        ["permission_denied"] = 403,
        ["step_up_required"] = 403,
        ["scope_missing"] = 403,
        ["read_only_credential"] = 403,
        ["tenant_reach_off"] = 403,
        ["no_access"] = 403,
        ["origin_refused"] = 403,
        ["bad_request"] = 400,
        ["rate_limited"] = 429,
        ["internal_error"] = 500,
        ["stale_write"] = 409,
        ["four_eyes_violation"] = 409,
        ["duplicate_key"] = 409,
        ["in_use"] = 409,
        ["system_row"] = 409,
        ["category_empty"] = 409,
        ["open_work"] = 409,
        ["request_pending"] = 409,
        ["invalid_transition"] = 409,
        ["approval_running"] = 409,
        ["decision_running"] = 409,
        ["idempotency_conflict"] = 409,
        ["already_watching"] = 409,
        ["already_participant"] = 409,
        ["lookup_not_done"] = 409,
        ["person_review_required"] = 409,
        ["risk_flagged"] = 409,
        ["own_suggestion"] = 409,
        ["same_agent"] = 409,
        ["open_actions"] = 409,
        ["evidence_missing"] = 409,
        ["last_admin"] = 409,
        ["role_in_use"] = 409,
        ["already_in_our_library"] = 409,
    };

    public static ProblemException Of(string code, string detail) =>
        new(StatusByCode.GetValueOrDefault(code, 422), code, detail);

    /// <summary>The one 404: a record that does not exist and one the caller may not see read alike.</summary>
    public static ProblemException NotFound(string detail = "Not found.") => Of("not_found", detail);

    public static ProblemException TooLarge() => new(413, "payload_too_large", "The request body is larger than this API reads.");

    public static ProblemException Invalid(string field, string code, string detail) =>
        new(422, "validation_error", detail) { Errors = [new FieldError(field, code, detail)] };

    internal static Task Write(HttpContext http, ProblemException problem)
    {
        http.Response.StatusCode = problem.Status;
        http.Response.ContentType = ContentType;
        var body = new ProblemBody(
            ReasonPhrases.GetReasonPhrase(problem.Status), problem.Status, problem.Detail, problem.Code,
            problem.RequiredPermission, problem.StepUpUrl, problem.Errors.Count > 0 ? problem.Errors : null);
        var node = JsonSerializer.SerializeToNode(body, JsonOptions.Api)!.AsObject();
        foreach (var (name, value) in problem.Extra ?? new Dictionary<string, object?>())
            node[name] = JsonSerializer.SerializeToNode(value, JsonOptions.Api);
        return http.Response.WriteAsync(node.ToJsonString(JsonOptions.Api), http.RequestAborted);
    }

    /// <summary>A body that is not JSON, or not the JSON its operation reads.</summary>
    public static ProblemException BadBody() => new(400, "bad_request", "The request body is not valid JSON for this operation.");

    /// <summary>
    /// The problem an exception is answered with. A JSON error is the caller's only when it came
    /// from reading the request body: stored JSON that does not parse is ours, and a 400 would
    /// blame the caller and leave no error line. The frame check covers the one route that
    /// reads its body by hand (PATCH /agents/{id}); every other body is bound by the framework,
    /// which answers 400 itself.
    /// </summary>
    public static ProblemException From(Exception? error) => error switch
    {
        ProblemException p => p,
        BadHttpRequestException { StatusCode: 413 } => TooLarge(),
        BadHttpRequestException => new ProblemException(400, "bad_request", "The request could not be read."),
        JsonException when error.StackTrace?.Contains(nameof(HttpRequestJsonExtensions), StringComparison.Ordinal) == true => BadBody(),
        // PostgreSQL stores no NUL character in text (SQLSTATE 22021). Only a caller's text can hold one, so it is the caller's request that is wrong.
        Npgsql.PostgresException { SqlState: "22021" } or { InnerException: Npgsql.PostgresException { SqlState: "22021" } } =>
            new ProblemException(400, "bad_request", "The request holds a character that cannot be stored."),
        _ => new ProblemException(500, "internal_error", "Something went wrong on our side. The request id identifies it."),
    };

    /// <summary>Turns every exception into a problem. An unexpected one is logged by type, stack frames and request id, never with its message, which can hold tenant content.</summary>
    public static void UseProblems(this WebApplication app)
    {
        app.UseExceptionHandler(handler => handler.Run(async http =>
        {
            var error = http.Features.Get<IExceptionHandlerFeature>()?.Error;
            var problem = From(error);
            if (problem.Status >= 500)
            {
                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ComplianceWatch.Errors")
                    .LogError(error, "Unhandled {ExceptionType} on {Method} {Route}, request {RequestId}",
                        error?.GetType().FullName, LogSafe.OneLine(http.Request.Method), http.GetEndpoint()?.DisplayName, LogSafe.OneLine(http.TraceIdentifier));
            }
            await Write(http, problem);
        }));
        // An expected refusal is answered here, before the exception handler sees it: that
        // middleware logs every exception at Error with its message, and a refusal's detail can
        // echo what the caller sent. Only the 5xx line above is logged, without any message.
        app.Use(async (http, next) =>
        {
            try
            {
                await next(http);
            }
            catch (ProblemException problem) when (!http.Response.HasStarted)
            {
                await Write(http, problem);
            }
        });
        app.UseStatusCodePages(async context =>
        {
            var http = context.HttpContext;
            if (http.Response.HasStarted || http.Response.ContentLength > 0) return;
            var code = http.Response.StatusCode switch
            {
                // The framework answers a body cut off at the limit with the bare status.
                413 => "payload_too_large",
                401 => "unauthenticated",
                403 => "forbidden",
                404 => "not_found",
                405 => "method_not_allowed",
                _ => "bad_request",
            };
            await Write(http, code == "payload_too_large" ? TooLarge() : new ProblemException(http.Response.StatusCode, code,
                code == "unauthenticated" ? "Sign in to continue." : "The request was refused."));
        });
    }

    private sealed record ProblemBody(
        string Title, int Status, string Detail, string Code,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RequiredPermission,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StepUpUrl,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FieldError>? Errors);
}

public static class JsonOptions
{
    /// <summary>camelCase on the wire (CONVENTIONS), the same options the endpoints use.</summary>
    public static readonly JsonSerializerOptions Api = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}
