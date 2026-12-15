using System.Globalization;
using System.Text.RegularExpressions;

namespace ComplianceWatch.Modules.Agents;

/// <summary>
/// What the source gateway reads from the environment (AGT-07, D-157, ADR 0077). Every bound is
/// checked when the settings load, so a value out of range stops the process instead of a fetch.
/// </summary>
public sealed partial record FetchSettings
{
    /// <summary>FETCH_ALLOWED_HOSTS: the only hosts fetched, each by exact name or as a parent of a subdomain. Empty refuses every fetch.</summary>
    public IReadOnlyList<string> AllowedHosts { get; init; } = [];
    /// <summary>EGRESS_PROXY_URL: the proxy every fetch leaves through. Without one nothing is fetched; there is no direct path.</summary>
    public string EgressProxyUrl { get; init; } = "";
    public int MaxBytes { get; init; } = 10_000_000;
    public int MaxChars { get; init; } = 40_000;
    public int TimeoutSeconds { get; init; } = 30;
    public int ParseSeconds { get; init; } = 20;
    public int MaxRedirects { get; init; } = 5;
    public int MaxLinks { get; init; } = 200;
    public int CacheMinutes { get; init; } = 15;
    public int RetentionDays { get; init; } = 90;
    public int StuckMinutes { get; init; } = 5;
    public int Concurrency { get; init; } = 4;

    // A full host name of at least two labels whose last label starts with a letter: never a
    // scheme, a path, a port, a wildcard, a bare top-level domain or an IP address.
    [GeneratedRegex(@"^(?=.{4,253}$)(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z](?:[a-z0-9-]{0,61}[a-z0-9])?$")]
    private static partial Regex HostName();

    public static FetchSettings Load(IConfiguration config, Platform.Settings platform)
    {
        int Int(string key, int fallback, int min, int max)
        {
            if (config[key] is not { Length: > 0 } raw) return fallback;
            var value = int.Parse(raw, CultureInfo.InvariantCulture);
            if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
            return value;
        }

        var hosts = (config["FETCH_ALLOWED_HOSTS"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(h => h.ToLowerInvariant().TrimEnd('.')).Distinct(StringComparer.Ordinal).ToList();
        if (hosts.FirstOrDefault(h => !HostName().IsMatch(h)) is { } bad)
            throw new InvalidOperationException($"FETCH_ALLOWED_HOSTS holds '{bad}', which is not a plain host name such as fi.se");
        var proxy = (config["EGRESS_PROXY_URL"] ?? "").Trim();
        if (proxy.Length > 0 && !(Uri.TryCreate(proxy, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0))
            throw new InvalidOperationException("EGRESS_PROXY_URL must be an http or https address without credentials");
        if (platform.IsProduction && hosts.Count > 0 && proxy.Length == 0)
            throw new InvalidOperationException("EGRESS_PROXY_URL is required in production when FETCH_ALLOWED_HOSTS names a host");
        var settings = new FetchSettings
        {
            AllowedHosts = hosts,
            EgressProxyUrl = proxy,
            MaxBytes = Int("FETCH_MAX_BYTES", 10_000_000, 1, 100_000_000),
            MaxChars = Int("FETCH_MAX_CHARS", 40_000, 1, 1_000_000),
            TimeoutSeconds = Int("FETCH_TIMEOUT_SECONDS", 30, 1, 300),
            ParseSeconds = Int("FETCH_PARSE_SECONDS", 20, 1, 300),
            MaxRedirects = Int("FETCH_MAX_REDIRECTS", 5, 0, 10),
            MaxLinks = Int("FETCH_MAX_LINKS", 200, 0, 1000),
            CacheMinutes = Int("FETCH_CACHE_MINUTES", 15, 0, 1440),
            RetentionDays = Int("FETCH_RETENTION_DAYS", 90, 1, 3650),
            StuckMinutes = Int("FETCH_STUCK_MINUTES", 5, 1, 1440),
            Concurrency = Int("FETCH_CONCURRENCY", 4, 1, 32),
        };
        // A fetch that is still inside its own limits must never be called stuck.
        if (settings.StuckMinutes * 60 <= settings.TimeoutSeconds + settings.ParseSeconds)
            throw new InvalidOperationException("FETCH_STUCK_MINUTES must be longer than FETCH_TIMEOUT_SECONDS plus FETCH_PARSE_SECONDS");
        return settings;
    }
}
