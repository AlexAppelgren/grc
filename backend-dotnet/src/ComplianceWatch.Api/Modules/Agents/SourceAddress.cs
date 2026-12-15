namespace ComplianceWatch.Modules.Agents;

/// <summary>
/// The one rule for an address the source gateway may fetch (AGT-07, ADR 0077), applied to the
/// address an agent asks for, to every redirect and to every link handed back: https only, no
/// credentials, port 443, a host name (never an IP address) on the allowlist by exact name or as
/// a subdomain. The address fetched is rebuilt from the parts that were checked, so what is
/// checked and what is fetched cannot differ.
/// </summary>
public static class SourceAddress
{
    public const int MaxLength = 2000;

    /// <summary>The normalised address (lower-case host, no port, no fragment), or the stable reason it is refused.</summary>
    public static (string? Url, string Reason) Check(string? raw, IReadOnlyList<string> allowedHosts)
    {
        var (host, url, reason) = Parts(raw);
        if (host is null) return (null, reason);
        if (!allowedHosts.Any(allowed => host == allowed || host.EndsWith("." + allowed, StringComparison.Ordinal))) return (null, "host_not_allowed");
        return url.Length <= MaxLength ? (url, "") : (null, "address_invalid");
    }

    /// <summary>
    /// An address written as a fetch row holds it, whatever host it names, so that an address a filing
    /// cites compares with the address a fetch asked for or ended at; null when it is not an address
    /// the gateway could have fetched under any allowlist.
    /// </summary>
    public static string? Normalised(string? raw) => Parts(raw) is { Host: not null, Url: { Length: <= MaxLength } url } ? url : null;

    /// <summary>The host and the rebuilt address of an https address with no credentials, port 443 and a host name; else the reason.</summary>
    private static (string? Host, string Url, string Reason) Parts(string? raw)
    {
        var text = (raw ?? "").Trim();
        if (text.Length is 0 or > MaxLength || !Uri.TryCreate(text, UriKind.Absolute, out var uri)) return (null, "", "address_invalid");
        if (uri.Scheme != Uri.UriSchemeHttps) return (null, "", "not_https");
        if (uri.UserInfo.Length > 0) return (null, "", "credentials_in_address");
        if (uri.Port != 443) return (null, "", "port_not_allowed");
        if (uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6) return (null, "", "ip_address_not_allowed");
        if (uri.HostNameType != UriHostNameType.Dns) return (null, "", "address_invalid");
        var host = uri.IdnHost.ToLowerInvariant().TrimEnd('.');
        return (host, $"https://{host}{uri.GetComponents(UriComponents.PathAndQuery, UriFormat.UriEscaped)}", "");
    }

    /// <summary>What is kept of an address that was refused: an http or https address without its credentials and fragment, the bare scheme of any other, nothing when it is not an address at all.</summary>
    public static string Shown(string? raw)
    {
        if (!Uri.TryCreate((raw ?? "").Trim(), UriKind.Absolute, out var uri)) return "";
        if (uri.Scheme is not ("http" or "https")) return uri.Scheme + ":";
        var shown = uri.GetComponents(UriComponents.Scheme | UriComponents.Host | UriComponents.Port | UriComponents.PathAndQuery, UriFormat.UriEscaped)
            .Replace("\0", "", StringComparison.Ordinal);
        return shown.Length <= MaxLength ? shown : shown[..MaxLength];
    }

    /// <summary>The host of a stored address, the most a log line says about it.</summary>
    public static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.IdnHost : "";
}
