using System.Globalization;
using System.Text.RegularExpressions;

namespace ComplianceWatch.Modules.Agents;

// The Django settings the agents app reads, by the same environment variable names, with the
// same defaults and bounds. AGENT_MODELS and AGENT_RUNTIME_RESOURCES are the SEB edition's:
// the models one of the library team's agents may run on, and the Agent Runtime resource each
// agent key is deployed as ("key=projects/<p>/locations/<region>/reasoningEngines/<id>" separated
// by ";", the resource name deploy.py prints). A setting, not a column: a redeploy changes it
// without a library proposal, and an agent without one fails its run as not started.
public sealed record AgentsSettings
{
    public static readonly string[] Cadences = ["daily", "weekly", "monthly", "manual"];
    public static readonly string[] Efforts = ["low", "medium", "high", "xhigh", "max"];

    public string MinCadence { get; init; } = "weekly";
    public int AgentsMax { get; init; } = 3;
    public int DefaultRunHour { get; init; } = 6;
    public int BeatMinutes { get; init; } = 15;
    public int RunsPerBeat { get; init; } = 5;
    public int RecentRuns { get; init; } = 5;
    public decimal PlatformMonthlyBudget { get; init; } = 150m;
    public int RunMaxMinutes { get; init; } = 360;
    public decimal RunBudgetLimit { get; init; } = 5m;
    public int ResearchPerMonth { get; init; } = 30;
    public int UrlTimeoutSeconds { get; init; } = 5;
    public int UrlMaxBytes { get; init; } = 1_000_000;
    public int UrlMaxRedirects { get; init; } = 3;
    public int UrlTotalSeconds { get; init; } = 15;
    public int UrlRatePerHour { get; init; } = 20;
    public int TopicMaxChars { get; init; } = 500;
    public IReadOnlyList<string> StandardsHosts { get; init; } = [];
    public int DescriptionMaxChars { get; init; } = 2000;
    public int SummaryDeadlineMs { get; init; } = 2000;
    public int SummaryFacts { get; init; } = 20;
    public int SummaryMaxTokens { get; init; } = 400;
    public int OutputMaxChars { get; init; } = 20000;
    public int FindingMaxChars { get; init; } = 20000;
    public int NoteMatchWords { get; init; } = 2;
    public int PriceInputPerMtok { get; init; } = 400;
    public int PriceOutputPerMtok { get; init; } = 2000;
    public string DefinitionsDir { get; init; } = "";
    public string AgentEffort { get; init; } = "high";
    public string LlmEffort { get; init; } = "low";
    public string Model { get; init; } = "";
    public IReadOnlyList<string> Models { get; init; } = [];
    public IReadOnlyDictionary<string, string> Resources { get; init; } = new Dictionary<string, string>();

    public static AgentsSettings Load(IConfiguration config, Platform.Settings platform)
    {
        string Str(string key, string fallback) => config[key] is { Length: > 0 } v ? v : fallback;
        int Int(string key, int fallback, int min, int max)
        {
            if (config[key] is not { Length: > 0 } raw) return fallback;
            var value = int.Parse(raw, CultureInfo.InvariantCulture);
            if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
            return value;
        }
        decimal Money(string key, string fallback) => decimal.Parse(Str(key, fallback), NumberStyles.Number, CultureInfo.InvariantCulture);
        string Choice(string key, string fallback, string[] allowed) =>
            Str(key, fallback) is var v && allowed.Contains(v) ? v : throw new InvalidOperationException($"{key} must be one of {string.Join(", ", allowed)}");
        IReadOnlyList<string> List(string key, string fallback) =>
            Str(key, fallback).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // On this edition every model is Gemini, named by GEMINI_MODEL; a definition file's `model`
        // records what its version was written for and is never sent to Vertex.
        var model = platform.GeminiModel;
        return new AgentsSettings
        {
            MinCadence = Choice("AGENT_MIN_CADENCE", "weekly", ["daily", "weekly", "monthly"]),
            AgentsMax = Int("AGENTS_PER_TENANT_MAX", 3, 0, 100),
            DefaultRunHour = Int("AGENT_DEFAULT_RUN_HOUR", 6, 0, 23),
            BeatMinutes = Int("AGENT_BEAT_INTERVAL_MINUTES", 15, 1, 1440),
            RunsPerBeat = Int("AGENT_RUNS_PER_BEAT", 5, 1, 1000),
            RecentRuns = Int("AGENT_RECENT_RUNS", 5, 1, 100),
            PlatformMonthlyBudget = Money("PLATFORM_AGENT_MONTHLY_BUDGET", "150.00"),
            RunMaxMinutes = Int("AGENT_RUN_MAX_MINUTES", 360, 15, 10_080),
            RunBudgetLimit = decimal.Round(Money("AGENT_RUN_BUDGET_LIMIT", "5.00"), 2),
            ResearchPerMonth = Int("RESEARCH_REQUESTS_PER_MONTH", 30, 1, 10_000),
            UrlTimeoutSeconds = Int("RESEARCH_URL_TIMEOUT_SECONDS", 5, 1, 60),
            UrlMaxBytes = Int("RESEARCH_URL_MAX_BYTES", 1_000_000, 1, 50_000_000),
            UrlMaxRedirects = Int("RESEARCH_URL_MAX_REDIRECTS", 3, 0, 10),
            UrlTotalSeconds = Int("RESEARCH_URL_TOTAL_SECONDS", 15, 1, 300),
            UrlRatePerHour = Int("RESEARCH_URL_RATE_PER_HOUR", 20, 1, 1000),
            TopicMaxChars = Int("AGENT_RESEARCH_TOPIC_MAX_CHARS", 500, 1, 10_000),
            StandardsHosts = List("STANDARDS_PUBLISHER_HOSTS",
                "iso.org,iec.ch,sis.se,ds.dk,standard.no,sfs.fi,evs.ee,lvs.lv,lasa.lrv.lt,din.de,dinmedia.de,bsigroup.com,nen.nl,austrian-standards.at,snv.ch,pcisecuritystandards.org"),
            DescriptionMaxChars = Int("AGENT_ACCESS_DESCRIPTION_MAX_CHARS", 2000, 1, 100_000),
            SummaryDeadlineMs = Int("WHAT_APPLIES_SUMMARY_DEADLINE_MS", 2000, 1, 60_000),
            SummaryFacts = Int("WHAT_APPLIES_SUMMARY_FACTS", 20, 1, 1000),
            SummaryMaxTokens = Int("WHAT_APPLIES_SUMMARY_MAX_TOKENS", 400, 1, 64_000),
            OutputMaxChars = Int("AI_GENERATION_OUTPUT_MAX_CHARS", 20000, 1, 1_000_000),
            FindingMaxChars = Int("AGENT_FINDING_MAX_CHARS", 20000, 1, 1_000_000),
            NoteMatchWords = Int("AGENT_ACCESS_NOTE_MATCH_WORDS", 2, 1, 20),
            PriceInputPerMtok = Int("LLM_PRICE_INPUT_MINOR_PER_MTOK", 400, 0, int.MaxValue),
            PriceOutputPerMtok = Int("LLM_PRICE_OUTPUT_MINOR_PER_MTOK", 2000, 0, int.MaxValue),
            DefinitionsDir = Str("AGENT_DEFINITIONS_DIR", Path.Combine(AppContext.BaseDirectory, "agents")),
            AgentEffort = Choice("AGENT_EFFORT", "high", Efforts),
            LlmEffort = Choice("LLM_EFFORT", "low", Efforts),
            Model = model,
            Models = List("AGENT_MODELS", model),
            Resources = Str("AGENT_RUNTIME_RESOURCES", "")
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(pair => pair.Split('=', 2))
                .Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim(), StringComparer.Ordinal),
        };
    }
}

/// <summary>A versioned definition file (`agents/&lt;key&gt;/v&lt;n&gt;/definition.yaml`), read as the
/// Django seed read it: the top-level scalars, folded blocks and tool names, refusing anything else.</summary>
public sealed record Definition(
    string Key, int Version, string Kind, string Status, string Description, string Scope, bool TenantConfigurable,
    string WritesTo, string Model, string ChangeNote, string Prompt, string DefaultCadence, IReadOnlyList<string> Tools)
{
    public bool Active => Status == "active";
}

public sealed class DefinitionException(string message) : Exception(message);

public static partial class DefinitionReader
{
    private static readonly string[] Required =
        ["id", "version", "kind", "status", "description", "scope", "tenant_configurable", "writes_to", "model", "change_note", "prompt", "default_cadence"];

    [GeneratedRegex("^[a-z][a-z0-9_]*$")] private static partial Regex Field();
    [GeneratedRegex(@"^\s+- name:(.*)$")] private static partial Regex ToolEntry();
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*$")] private static partial Regex ToolName();
    [GeneratedRegex(@"\s+#.*$")] private static partial Regex Comment();
    [GeneratedRegex(@"^\s+([a-z][a-z0-9_]*):\s*([0-9]{1,9})\s*(?:#.*)?$")] private static partial Regex BudgetEntry();

    /// <summary>The whole numbers under `budget_defaults:` of a definition file, by name. A file the build does not ship, or one without the block, has none.</summary>
    public static IReadOnlyDictionary<string, int> Budgets(string path)
    {
        var budgets = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!File.Exists(path)) return budgets;
        var lines = File.ReadAllLines(path);
        foreach (var line in lines.Skip(Array.IndexOf(lines, "budget_defaults:") is var start and >= 0 ? start + 1 : lines.Length))
        {
            if (line.Trim().Length > 0 && !char.IsWhiteSpace(line[0])) break;
            if (BudgetEntry().Match(line) is { Success: true } entry)
                budgets[entry.Groups[1].Value] = int.Parse(entry.Groups[2].Value, CultureInfo.InvariantCulture);
        }
        return budgets;
    }

    public static Definition Read(string path)
    {
        var lines = File.ReadAllLines(path);
        var scalars = Scalars(lines);
        var missing = Required.Where(n => !scalars.ContainsKey(n)).ToList();
        if (missing.Count > 0) throw new DefinitionException($"missing {string.Join(", ", missing)}");
        if (!int.TryParse(scalars["version"], NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            throw new DefinitionException("version must be a whole number");
        foreach (var (name, allowed) in new[] { ("scope", new[] { "platform", "tenant" }), ("writes_to", new[] { "library", "tenant" }), ("default_cadence", AgentsSettings.Cadences) })
            if (!allowed.Contains(scalars[name])) throw new DefinitionException($"{name} must be one of {string.Join(", ", allowed)}");
        if (scalars["tenant_configurable"] is not ("true" or "false")) throw new DefinitionException("tenant_configurable must be true or false");
        return new Definition(scalars["id"], version, scalars["kind"], scalars["status"], scalars["description"], scalars["scope"],
            scalars["tenant_configurable"] == "true", scalars["writes_to"], scalars["model"], scalars["change_note"], scalars["prompt"],
            scalars["default_cadence"], Tools(lines));
    }

    private static Dictionary<string, string> Scalars(string[] lines)
    {
        var scalars = new Dictionary<string, string>(StringComparer.Ordinal);
        var i = 0;
        while (i < lines.Length)
        {
            var line = lines[i++];
            if (line.Trim().Length == 0 || char.IsWhiteSpace(line[0]) || line.TrimStart().StartsWith('#')) continue;
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0 || !Field().IsMatch(line[..colon])) throw new DefinitionException($"line {i}: expected `name: value` at the start of a line");
            var value = Comment().Replace(line[(colon + 1)..], "").Trim();
            if (value == ">")
            {
                var parts = new List<string>();
                while (i < lines.Length && (lines[i].Trim().Length == 0 || char.IsWhiteSpace(lines[i][0])))
                {
                    if (lines[i].Trim().Length > 0) parts.Add(lines[i].Trim());
                    i++;
                }
                value = string.Join(' ', parts);
            }
            else if (value.Length == 0) continue;
            else if ("\"'[{&*!|".Contains(value[0])) throw new DefinitionException($"line {i}: not a plain scalar this reader can read");
            scalars[line[..colon]] = value;
        }
        return scalars;
    }

    private static List<string> Tools(string[] lines)
    {
        var start = Array.IndexOf(lines, "tools:");
        if (start < 0) throw new DefinitionException("missing tools");
        var names = new List<string>();
        foreach (var line in lines.Skip(start + 1))
        {
            if (line.Trim().Length > 0 && !char.IsWhiteSpace(line[0]) && !line.StartsWith('#')) break;
            if (!line.TrimStart().StartsWith("- ", StringComparison.Ordinal)) continue;
            var entry = ToolEntry().Match(line);
            var name = entry.Success ? Comment().Replace(entry.Groups[1].Value, "").Trim() : "";
            if (!ToolName().IsMatch(name)) throw new DefinitionException("a tool entry opens with `- name: <tool>`");
            names.Add(name);
        }
        return names.Count > 0 ? names : throw new DefinitionException("tools lists no tool");
    }
}
