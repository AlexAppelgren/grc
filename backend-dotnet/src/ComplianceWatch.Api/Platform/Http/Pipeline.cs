using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using Microsoft.AspNetCore.Http.Features;

namespace ComplianceWatch.Platform.Http;

public static partial class Pipeline
{
    [GeneratedRegex("^[A-Za-z0-9._:-]{1,128}$")]
    private static partial Regex SafeRequestId();

    /// <summary>
    /// The request id (taken from X-Request-ID when it is well formed, else new) and the
    /// Server-Timing header with the app time, with a WARNING above API_BUDGET_MS (NFR-02).
    /// </summary>
    public static void UseRequestIdAndTiming(this WebApplication app, Settings settings)
    {
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ComplianceWatch.Budget");
        app.Use(async (http, next) =>
        {
            var incoming = http.Request.Headers["X-Request-ID"].ToString();
            http.TraceIdentifier = SafeRequestId().IsMatch(incoming) ? incoming : Guid.NewGuid().ToString("N");
            var clock = Stopwatch.StartNew();
            http.Response.OnStarting(() =>
            {
                var ms = clock.Elapsed.TotalMilliseconds;
                http.Response.Headers["X-Request-ID"] = http.TraceIdentifier;
                http.Response.Headers["Server-Timing"] = string.Create(CultureInfo.InvariantCulture, $"app;dur={ms:F1}");
                // An API answer holds SEB's content: no browser or proxy keeps a copy unless the route said otherwise.
                if (http.Request.Path.StartsWithSegments("/api") && !http.Response.Headers.ContainsKey("Cache-Control"))
                    http.Response.Headers.CacheControl = "no-store";
                if (ms > settings.ApiBudgetMs && http.Request.Path.StartsWithSegments("/api"))
                    log.LogWarning("{Method} {Route} took {Ms:F0} ms, over the {Budget} ms budget",
                        LogSafe.OneLine(http.Request.Method), http.GetEndpoint()?.DisplayName, ms, settings.ApiBudgetMs);
                return Task.CompletedTask;
            });
            // Every log line written while the request runs names it. The id is already one line (the pattern above, or a GUID).
            using (log.BeginScope(new Dictionary<string, object?> { ["requestId"] = LogSafe.OneLine(http.TraceIdentifier) }))
                await next(http);
        });
    }

    /// <summary>
    /// No route that takes JSON reads more than REQUEST_BODY_MAX_BYTES, checked before the
    /// caller is known: a body is bound before its route's gate runs. A larger one answers 413
    /// `payload_too_large`. A form carries a file and keeps the limit of its own route.
    /// </summary>
    public static void UseRequestBodyLimit(this WebApplication app)
    {
        app.Use(async (http, next) =>
        {
            if (!http.Request.HasFormContentType)
            {
                var max = http.RequestServices.GetRequiredService<Settings>().RequestBodyMaxBytes;
                if (http.Request.ContentLength > max) throw Problems.TooLarge();
                // A body sent without a length is cut off by the server at the same size.
                if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = max;
            }
            await next(http);
        });
    }

    /// <summary>
    /// A browser write must come from the app's own origin. The session cookie is SameSite=Lax;
    /// this closes the rest of cross-site request forgery for cookie-authenticated writes.
    /// A machine call carries a bearer token and no cookie, so it is not checked.
    /// </summary>
    public static void UseSameOriginWrites(this WebApplication app, Settings settings)
    {
        app.Use(async (http, next) =>
        {
            var unsafeMethod = !(HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || HttpMethods.IsOptions(http.Request.Method));
            var hasBearer = http.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.Ordinal);
            if (unsafeMethod && !hasBearer && http.Request.Path.StartsWithSegments("/api"))
            {
                var origin = http.Request.Headers.Origin.ToString();
                if (origin.Length > 0 && !string.Equals(origin, settings.AppBaseUrl, StringComparison.OrdinalIgnoreCase))
                {
                    await Problems.Write(http, Problems.Of("origin_refused", "This request did not come from the app."));
                    return;
                }
            }
            await next(http);
        });
    }

}

/// <summary>
/// Every write runs in one database transaction that commits before the response is written,
/// and only when the result is a success (Django's ATOMIC_REQUESTS). The audit row of a change
/// can never commit without the change, or the change without its audit row (AC-AUD1).
/// Applied to the whole /api group; a GET writes nothing and opens none.
/// </summary>
public sealed class WriteTransactionFilter(AppDb db) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || db.Database.CurrentTransaction is not null)
            return await next(context);
        await using var tx = await db.Database.BeginTransactionAsync(http.RequestAborted);
        var result = await next(context);
        var status = (result as IStatusCodeHttpResult)?.StatusCode ?? 200;
        if (status < 400) await tx.CommitAsync(http.RequestAborted);
        return result;
    }
}
