using System.Text.Json;

namespace ComplianceWatch.Modules.Agents;

/// <summary>
/// `ComplianceWatch.Api fetch-source URL [--summary]`: what the source gateway hands an agent for
/// one address (AGT-07, ADR 0077), with no agent, no model and no database. It runs the worker's
/// own fetcher, so the allowlist (FETCH_ALLOWED_HOSTS), the proxy (EGRESS_PROXY_URL), the limits
/// and the content screen are the configured ones, and nothing is stored or audited. It answers
/// "can the agents read this page, and what do they see" before a source is added to the allowlist.
/// The names it prints are those of `GET /source-fetches/{fetchId}`, and one more for whoever judges
/// a flag: `screenRules`, the content screen's rules that the visible text trips. A flagged page
/// with none of them was flagged for what it hides.
/// </summary>
internal static class FetchSourceCommand
{
    public const string Name = "fetch-source";
    private const string Usage = "usage: fetch-source URL [--summary]";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Runs the command and answers its exit code: 0 an answer came back, 1 refused or failed, 2 a usage error.</summary>
    public static async Task<int> Run(IServiceProvider services, IReadOnlyList<string> args, TextWriter output, TextWriter errors, CancellationToken ct)
    {
        var addresses = args.Where(a => a != "--summary").ToList();
        if (addresses.Count != 1 || addresses[0].StartsWith('-'))
        {
            errors.WriteLine(Usage);
            return 2;
        }
        // A deployed container's output is its log, and a page's text never goes to a log.
        var summary = args.Contains("--summary") || services.GetRequiredService<Platform.Settings>().IsProduction;
        var outcome = await services.GetRequiredService<SourceFetcher>().Fetch(addresses[0], ct);
        var page = outcome.Page ?? PageRead.Nothing;
        output.WriteLine(JsonSerializer.Serialize(new
        {
            url = SourceAddress.Shown(addresses[0]), status = outcome.Status, reasonCode = outcome.ReasonCode.Length == 0 ? null : outcome.ReasonCode,
            finalUrl = outcome.FinalUrl, httpStatus = outcome.HttpStatus, contentType = outcome.ContentType, sha256 = outcome.Sha256,
            riskFlags = page.RiskFlags, screenRules = Platform.ContentScreen.MatchedRules(page.Text), truncated = page.Truncated,
            characters = page.Text.Length, linkCount = page.Links.Count,
            links = summary ? null : page.Links, text = summary ? null : page.Text,
        }, Json));
        return outcome.Status == "done" ? 0 : 1;
    }
}
