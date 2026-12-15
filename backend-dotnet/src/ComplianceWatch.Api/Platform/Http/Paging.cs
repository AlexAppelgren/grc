using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Platform.Http;

/// <summary>One page of a list: the rows and the total at the moment of the call (the contract's `*Page` shape).</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, int Total);

/// <summary>
/// limit and offset as the contract states them: 20 by default, PAGE_SIZE_MAX at most, offset
/// at most 100000. A larger value is refused with 422, never quietly trimmed (hardening H1).
/// </summary>
public static class Paging
{
    public const int MaxOffset = 100_000;

    public static (int Limit, int Offset) Validate(Settings settings, int? limit, int? offset)
    {
        var l = limit ?? settings.PageSizeDefault;
        var o = offset ?? 0;
        if (l < 1 || l > settings.PageSizeMax)
            throw Problems.Invalid("limit", "out_of_range", $"limit must be between 1 and {settings.PageSizeMax}.");
        if (o < 0 || o > MaxOffset)
            throw Problems.Invalid("offset", "out_of_range", $"offset must be between 0 and {MaxOffset}.");
        return (l, o);
    }

    public static async Task<Page<T>> ToPage<T>(this IQueryable<T> query, (int Limit, int Offset) page, CancellationToken ct) =>
        new(await query.Skip(page.Offset).Take(page.Limit).ToListAsync(ct), await query.CountAsync(ct));
}

/// <summary>
/// Optimistic concurrency on versioned records (CAS-08): a write names the version it read in
/// If-Match, and a write to a version that is no longer current is refused with 409 stale_write.
/// </summary>
public static class IfMatch
{
    public static int Required(HttpContext http)
    {
        var raw = http.Request.Headers.IfMatch.ToString().Trim().Trim('"').Replace("W/", "", StringComparison.Ordinal).Trim('"');
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            throw Problems.Invalid("If-Match", "required", "Send the version you read in If-Match.");
        return version;
    }

    public static void Check(int expected, int current)
    {
        if (expected != current)
            throw Problems.Of("stale_write", "Someone changed this while you were editing. Reload to see their change.");
    }
}
