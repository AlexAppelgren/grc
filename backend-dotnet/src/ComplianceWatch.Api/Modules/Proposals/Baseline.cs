using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Agents;
using ComplianceWatch.Modules.Watch;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Proposals;

// The library baseline, filed through the proposal door (ADR 0065, D-118; PRO-01, INV-01, INV-03),
// ported from backend/apps/proposals/baseline.py. The baseline folder holds the shared library's
// starting inventory as reviewed data, each entry in the shape POST /proposals takes. This files
// what the library does not hold as proposals of the platform agent `library-baseline`; the
// command `file-library-baseline` is that agent's runner. It decides nothing: a second,
// independent principal approves each proposal, and `proposal_four_eyes` refuses this agent as
// its own reviewer.
//
// One call files a `new_instrument` per instrument not held, a `new_obligation` per duty whose
// instrument is held, a `new_instrument_summary` per held instrument without one (INV-09, D-124),
// a `new_provision`, the law's own words, per provision whose instrument and every duty it names
// are held (INV-02), and a `new_obligation_version` per correction of a held duty whose every
// named provision is held (D-144). Never an entry open in the queue, and never one filed before
// unchanged: the retry key carries the entry's content hash, computed as Python computes it, so a
// database the Django edition filed is recognised. Each entry is filed in its own transaction, so
// a refused entry stops nothing else; its refusal is audited under the agent with its retry key, and
// the schedule files it again only in other words, while an operator's command asks again. Runs hold
// at most WATCH_RUN_MAX_PROPOSALS.

/// <summary>One proposal the baseline asks for, as its file holds it. `Instrument` is the stable key of
/// the instrument it is or sits under; `RetryKey` is the key this agent files it under.</summary>
internal sealed record BaselineEntry(
    string Tranche, string Kind, string Key, string Instrument, string Title, JsonObject Payload,
    IReadOnlyDictionary<string, string> FieldSources, string SourceUrl, string SourceLabel)
{
    public string RetryKey { get; } = LibraryBaseline.RetryKeyOf(Kind, Key, Title, Payload, FieldSources, SourceUrl, SourceLabel);
}

/// <summary>What one call did, per tranche and kind, and every entry the door refused. `Waiting` counts the
/// entries whose instrument, for a provision whose duties, or for a correction whose duty or named
/// provisions, the library does not hold yet.</summary>
internal sealed class BaselineReport
{
    public Dictionary<(string Tranche, string Kind), int> Filed { get; } = [];
    public Dictionary<(string Tranche, string Kind), int> Held { get; } = [];
    public Dictionary<(string Tranche, string Kind), int> Open { get; } = [];
    public Dictionary<(string Tranche, string Kind), int> Decided { get; } = [];
    public Dictionary<(string Tranche, string Kind), int> Waiting { get; } = [];
    public List<(string Key, string Code, string Detail)> Refused { get; } = [];
    /// <summary>Due entries left alone because the door refused them before in the same words.</summary>
    public int RefusedBefore { get; set; }
    public int Runs { get; set; }

    public static void Count(Dictionary<(string, string), int> tally, BaselineEntry entry) =>
        tally[(entry.Tranche, entry.Kind)] = tally.GetValueOrDefault((entry.Tranche, entry.Kind)) + 1;
}

internal sealed class LibraryBaseline(AppDb db, ProposalLogic logic, AgentsCore core, RunReports reports, SourcesLogic sources, Auditor auditor, ProposalsSettings settings)
{
    public const string AgentKey = "library-baseline";
    /// <summary>Who opens the runs and registers the sources.</summary>
    public static readonly Actor RunActor = Actor.System("file_library_baseline");
    /// <summary>The pages the watch should check for the baseline's records, beside its tranches.</summary>
    public const string SourcesFile = "sources.json";
    public const string SummaryLanguage = "en";
    /// <summary>The audit action of an entry the door refused, under the agent, with its retry key and code.</summary>
    public const string EntryRefused = "library_baseline.entry_refused";
    /// <summary>The fields of a provision's file entry the door takes as they stand; the rest of the entry says
    /// where and when its text was read.</summary>
    private static readonly string[] ProvisionFields =
        ["key", "instrument", "provisionKind", "refLabel", "heading", "texts", "originalLanguage", "isMachine", "officialLanguages", "obligations"];

    private const string Instrument = Kinds.NewInstrument;
    private const string Obligation = Kinds.NewObligation;
    private const string Summary = Kinds.NewInstrumentSummary;
    private const string Provision = Kinds.NewProvision;
    private const string Correction = Kinds.NewObligationVersion;

    // --- The entries ---

    public static IReadOnlyList<string> Tranches(string folder) =>
        [.. Directory.GetFiles(folder, "*.json").Select(Path.GetFileName).Where(n => n != SourcesFile)
            .Select(n => Path.GetFileNameWithoutExtension(n)!).Order(StringComparer.Ordinal)];

    /// <summary>Every entry of the named tranches of `folder`, or of all: each instrument, then its duties, its
    /// summary and its provisions, and after them the tranche's corrections of its duties. An unknown tranche is
    /// 422 naming the tranches; an entry whose payload does not parse is its kind's refusal.</summary>
    public List<BaselineEntry> Load(IReadOnlyCollection<string> only, string folder)
    {
        var names = Tranches(folder);
        var unknown = only.Except(names).Distinct().Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
            throw Problems.Of("validation_error", $"No such tranche: {string.Join(", ", unknown)}. Tranches: {string.Join(", ", names)}.");
        var entries = new List<BaselineEntry>();
        foreach (var name in names)
        {
            if (only.Count > 0 && !only.Contains(name)) continue;
            var data = Read(Path.Combine(folder, $"{name}.json"))!;
            var summaries = new Dictionary<string, JsonObject>();
            foreach (var summary in Part(folder, "summaries", name)?["summaries"]!.AsArray() ?? []) summaries[Str(summary, "key")] = summary!.AsObject();
            var provisions = (Part(folder, "provisions", name)?["provisions"]!.AsArray() ?? []).Select(p => p!.AsObject()).ToLookup(p => Str(p, "instrument"));
            var duties = new Dictionary<string, (string Instrument, JsonObject Payload)>();
            foreach (var item in data["instruments"]!.AsArray())
                foreach (var duty in item!["obligations"]?.AsArray() ?? [])
                    duties[Str(duty!["payload"], "key")] = (Str(item["payload"], "key"), duty["payload"]!.AsObject());
            foreach (var item in data["instruments"]!.AsArray().Select(i => i!.AsObject()))
            {
                var payload = item["payload"]!.AsObject();
                var key = Str(payload, "key");
                entries.Add(Entry(name, Instrument, item, payload, key));
                foreach (var duty in item["obligations"]?.AsArray() ?? [])
                {
                    var body = duty!["payload"]!.DeepClone().AsObject();
                    body["instrument"] = key;
                    entries.Add(Entry(name, Obligation, duty.AsObject(), body, key));
                }
                if (summaries.TryGetValue(key, out var summary))
                {
                    var written = Written($"Add a summary of {Str(payload, "shortName")}, {Str(payload, "officialRef")}", summary);
                    var body = new JsonObject { ["instrument"] = key, ["summaries"] = summary["text"]!.DeepClone(), ["originalLanguage"] = SummaryLanguage };
                    entries.Add(Entry(name, Summary, written, body, key, key));
                }
                foreach (var provision in provisions[key])
                {
                    var written = Written($"Add the text of {Str(provision, "refLabel")}, {Str(payload, "officialRef")}, as read on {Str(provision, "readOn")}", provision);
                    // Copied, never reworded: a field left out or null (a heading) is the door's default.
                    var body = new JsonObject(ProvisionFields.Where(f => provision[f] is not null).Select(f => KeyValuePair.Create(f, (JsonNode?)provision[f]!.DeepClone())));
                    entries.Add(Entry(name, Provision, written, body, key));
                }
            }
            foreach (var correction in Part(folder, "corrections", name)?["obligations"]!.AsArray().Select(c => c!.AsObject()) ?? [])
            {
                // The proposal carries no reasoning of its own, so its one line says why.
                var written = correction.DeepClone().AsObject();
                written["title"] = $"{Str(correction, "title").TrimEnd('.')}. {Str(correction, "why")}";
                var (instrument, duty) = duties.TryGetValue(Str(correction, "key"), out var found) ? found : ("", new JsonObject());
                // In force from the duty's own start: a duty that applies from a date carries it, so the
                // correction is the later version of that day and wins.
                var body = correction["payload"]!.DeepClone().AsObject();
                foreach (var part in new[] { "effectiveFrom", "effectiveFromPrecision" })
                    if (duty.ContainsKey(part)) body[part] = duty[part]?.DeepClone();
                entries.Add(Entry(name, Correction, written, body, instrument, Str(correction, "key")));
            }
        }
        return entries;
    }

    private static JsonNode? Read(string path) => JsonNode.Parse(System.IO.File.ReadAllText(path, Encoding.UTF8));

    /// <summary>A tranche's summaries, provisions or corrections, or null when it has no such file.</summary>
    private static JsonNode? Part(string folder, string kind, string tranche)
    {
        var path = Path.Combine(folder, kind, $"{tranche}.json");
        return System.IO.File.Exists(path) ? Read(path) : null;
    }

    private static string Str(JsonNode? node, string name) => node![name]!.GetValue<string>();

    private static JsonObject Written(string title, JsonObject from) =>
        new() { ["title"] = title, ["source"] = from["source"]!.DeepClone(), ["sourceLabel"] = from["sourceLabel"]!.DeepClone() };

    /// <summary>An entry whose every sourced field names a page: its own in `fieldSources`, else the entry's `source`.</summary>
    private BaselineEntry Entry(string tranche, string kind, JsonObject item, JsonObject payload, string instrument, string key = "")
    {
        var source = Str(item, "source");
        var sourced = PayloadJson.Parse(Kinds.All[kind].Payload, payload.ToJsonString(), settings).SourcedFields();
        var fieldSources = sourced.ToDictionary(f => f, _ => source);
        foreach (var (field, given) in item["fieldSources"]?.AsObject() ?? []) fieldSources[field] = given!.GetValue<string>();
        return new BaselineEntry(tranche, kind, key.Length > 0 ? key : Str(payload, "key"), instrument, Str(item, "title"), payload,
            fieldSources, source, Str(item, "sourceLabel"));
    }

    // --- The retry key ---

    /// <summary>`baseline:[correction:]<key>:<hash>`, the hash the first 32 hex digits of the SHA-256 of Python's
    /// `json.dumps([kind, title, payload, fieldSources, sourceUrl, sourceLabel], sort_keys=True, ensure_ascii=False)`.
    /// A correction's key names the duty it corrects, which already holds a key of its own.</summary>
    public static string RetryKeyOf(string kind, string key, string title, JsonObject payload, IReadOnlyDictionary<string, string> fieldSources,
        string sourceUrl, string sourceLabel)
    {
        var json = new StringBuilder();
        json.Append('[');
        PythonJson.Write(json, JsonValue.Create(kind));
        json.Append(", ");
        PythonJson.Write(json, JsonValue.Create(title));
        json.Append(", ");
        PythonJson.Write(json, payload);
        json.Append(", ");
        PythonJson.Write(json, new JsonObject(fieldSources.Select(s => KeyValuePair.Create(s.Key, (JsonNode?)JsonValue.Create(s.Value)))));
        json.Append(", ");
        PythonJson.Write(json, JsonValue.Create(sourceUrl));
        json.Append(", ");
        PythonJson.Write(json, JsonValue.Create(sourceLabel));
        json.Append(']');
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json.ToString())))[..32];
        return $"baseline:{(kind == Correction ? "correction:" : "")}{key}:{digest}";
    }

    // --- What the library holds ---

    /// <summary>What the library and the queue hold for the entries in hand, read in eight queries: the stable keys
    /// held (lowercased), the keys open in the queue per kind, the retry keys this agent ever filed, and for the
    /// corrections the ids of the duties they target and those with a version open in the queue. The library's
    /// shared zone only: the organisation's own records are not the baseline's (Django read them hidden).</summary>
    private sealed record Held(
        HashSet<string> Instruments, HashSet<string> Obligations, HashSet<string> Summarised, HashSet<string> Provisions,
        HashSet<(string Kind, string Key)> Open, HashSet<string> Filed, Dictionary<string, Guid> Targets, HashSet<string> CorrectionsOpen,
        HashSet<string> Refused);

    private sealed class OpenRow
    {
        public string Kind { get; set; } = "";
        public string? Key { get; set; }
        public string? For { get; set; }
    }

    /// <summary>The duties a provision names as citing it, lowercased as the held keys are; none for every other kind.</summary>
    private static HashSet<string> Cited(BaselineEntry entry) => entry.Kind == Provision
        ? [.. (entry.Payload["obligations"]?.AsArray() ?? []).Select(k => k!.GetValue<string>().ToLowerInvariant())]
        : [];

    /// <summary>The provisions a correction names as its duty's citations; none for every other kind.</summary>
    private static HashSet<string> Named(BaselineEntry entry) => entry.Kind == Correction
        ? [.. (entry.Payload["provisions"]?.AsArray() ?? []).Select(k => k!.GetValue<string>())]
        : [];

    private async Task<Held> Holdings(List<BaselineEntry> entries, CancellationToken ct)
    {
        HashSet<string> KeysOf(string kind) => [.. entries.Where(e => e.Kind == kind).Select(e => e.Key)];
        var parents = entries.Where(e => e.Kind is not (Instrument or Correction)).Select(e => e.Instrument);
        var wantedInstruments = KeysOf(Instrument).Concat(parents).Select(k => k.ToLowerInvariant()).Distinct().ToList();
        var wantedObligations = KeysOf(Obligation).Select(k => k.ToLowerInvariant()).Concat(entries.SelectMany(Cited)).Distinct().ToList();
        var provisionKeys = KeysOf(Provision).Concat(entries.SelectMany(Named)).Distinct().ToList();
        var corrected = KeysOf(Correction).Select(k => k.ToLowerInvariant()).Distinct().ToList();

        var instruments = await db.Instruments.Where(i => !i.Private && wantedInstruments.Contains(i.StableKey.ToLower()))
            .Select(i => i.StableKey.ToLower()).ToListAsync(ct);
        var obligations = await db.Obligations.Where(o => !o.Private && wantedObligations.Contains(o.StableKey.ToLower()))
            .Select(o => o.StableKey.ToLower()).ToListAsync(ct);
        var summarised = await db.InstrumentSummaries.Where(s => !s.Instrument.Private).Select(s => s.Instrument.StableKey.ToLower()).Distinct().ToListAsync(ct);
        // A provision's key is lowercase wherever it came from: the door and the checker both hold it to that.
        var provisions = await db.Provisions.Where(p => provisionKeys.Contains(p.StableKey)).Select(p => p.StableKey).ToListAsync(ct);
        string[] queued = [Instrument, Obligation, Summary, Provision];
        var open = await db.Database.SqlQuery<OpenRow>($"""
            SELECT kind AS "Kind", payload ->> 'key' AS "Key", payload ->> 'instrument' AS "For"
            FROM proposal WHERE status = 'open' AND NOT private AND kind = ANY({queued})
            """).ToListAsync(ct);
        var filed = await db.Proposals.Where(p => p.ProposedByAgent!.Key == AgentKey && p.IdempotencyKey != null && p.IdempotencyKey.StartsWith("baseline:"))
            .Select(p => p.IdempotencyKey!).ToListAsync(ct);
        // Read through the audit trail's subject index, as the agent's skipped runs are.
        var refused = await db.Database.SqlQuery<string>($"""
            SELECT after ->> 'retryKey' AS "Value" FROM audit_event
            WHERE subject_type = 'agent' AND subject_id IN (SELECT id FROM agent WHERE key = {AgentKey} AND scope = 'platform') AND action = {EntryRefused}
            """).ToListAsync(ct);
        var targets = new Dictionary<string, Guid>();
        var correctionsOpen = new HashSet<string>();
        if (corrected.Count > 0)
        {
            foreach (var duty in await db.Obligations.Where(o => !o.Private && o.Status == "active" && corrected.Contains(o.StableKey.ToLower()))
                         .Select(o => new { Key = o.StableKey.ToLower(), o.Id }).ToListAsync(ct))
                targets[duty.Key] = duty.Id;
            var ids = targets.Values.ToList();
            var waiting = (await db.Proposals.Where(p => p.Status == "open" && p.Kind == Correction && p.TargetId != null && ids.Contains(p.TargetId.Value))
                .Select(p => p.TargetId!.Value).ToListAsync(ct)).ToHashSet();
            correctionsOpen = [.. targets.Where(t => waiting.Contains(t.Value)).Select(t => t.Key)];
        }
        return new Held([.. instruments], [.. obligations], [.. summarised], [.. provisions],
            // A summary is open under the instrument it is for; every other kind under its own key.
            [.. open.Select(r => (r.Kind, (r.Kind == Summary ? r.For : r.Key) ?? ""))], [.. filed], targets, correctionsOpen, [.. refused]);
    }

    /// <summary>Where `entry` stands: `held`, `open`, `decided`, `waiting` for its instrument or, a provision, for a duty
    /// it names, or `due`. A correction is never held: it is `open` while any version of its duty waits in the queue,
    /// whoever filed it, `decided` once filed in these words, and `waiting` until its duty and every provision it
    /// names are held.</summary>
    private static string State(BaselineEntry entry, Held library)
    {
        var key = entry.Key.ToLowerInvariant();
        if (entry.Kind == Correction)
        {
            if (library.CorrectionsOpen.Contains(key)) return "open";
            if (library.Filed.Contains(entry.RetryKey)) return "decided";
            if (!library.Targets.ContainsKey(key) || !Named(entry).IsSubsetOf(library.Provisions)) return "waiting";
            return "due";
        }
        var held = entry.Kind switch
        {
            Instrument => library.Instruments,
            Obligation => library.Obligations,
            Summary => library.Summarised,
            _ => library.Provisions,
        };
        if (held.Contains(key)) return "held";
        if (library.Open.Contains((entry.Kind, entry.Key))) return "open";
        if (library.Filed.Contains(entry.RetryKey)) return "decided";
        if (entry.Kind != Instrument && !library.Instruments.Contains(entry.Instrument.ToLowerInvariant())) return "waiting";
        if (!Cited(entry).IsSubsetOf(library.Obligations)) return "waiting";
        return "due";
    }

    // --- Filing ---

    /// <summary>File every due entry of the named tranches, or of all. A dry run files nothing and reports what a real
    /// one would. An entry the door refused before in the same words is filed again only when `askAgain` (an operator's
    /// command); the schedule leaves it. `folder` names another folder of tranches than the setting's, as the tests'
    /// fixtures are.</summary>
    public async Task<BaselineReport> File(IReadOnlyCollection<string> only, bool dryRun, bool askAgain, string folder, CancellationToken ct)
    {
        var entries = Load(only, folder);
        var report = new BaselineReport();
        var library = await Holdings(entries, ct);
        var due = new List<BaselineEntry>();
        foreach (var entry in entries)
        {
            switch (State(entry, library))
            {
                case "due" when !askAgain && library.Refused.Contains(entry.RetryKey): report.RefusedBefore++; break;
                case "due": due.Add(entry); break;
                case "held": BaselineReport.Count(report.Held, entry); break;
                case "open": BaselineReport.Count(report.Open, entry); break;
                case "decided": BaselineReport.Count(report.Decided, entry); break;
                default: BaselineReport.Count(report.Waiting, entry); break;
            }
        }
        if (dryRun)
        {
            foreach (var entry in due) BaselineReport.Count(report.Filed, entry);
            return report;
        }
        foreach (var batch in due.Chunk(settings.RunMaxProposals)) await FileRun(batch, report, library.Targets, ct);
        return report;
    }

    /// <summary>One run of the agent: opened, a transaction per entry, closed with what it filed. Opened to be run
    /// here, so the launcher never hands it to Agent Runtime. `targets` are the ids of the duties the corrections
    /// correct, by lowercased key.</summary>
    private async Task FileRun(BaselineEntry[] batch, BaselineReport report, Dictionary<string, Guid> targets, CancellationToken ct)
    {
        var agent = await db.Agents.SingleAsync(a => a.Key == AgentKey && a.Scope == "platform", ct);
        var run = await db.InTransaction(async () =>
            await core.Open(new AgentsCore.OpenRequest(await core.Pin(agent, ct), "manual", RunActor, HandOver: false), ct), ct);
        report.Runs++;
        var filed = 0;
        var proposer = new Proposer(new Actor(ActorType.Agent, agent.Id, AgentKey), null, null, agent.Id);
        foreach (var entry in batch)
        {
            Guid? target = entry.Kind == Correction && targets.TryGetValue(entry.Key.ToLowerInvariant(), out var duty) ? duty : null;
            var body = new ProposalCreateBody(entry.Kind, entry.Title, entry.Payload.DeepClone().AsObject(),
                TargetType: target is null ? "" : Kinds.ObligationTarget, TargetId: target, AgentRunId: run.Id,
                FieldSources: new Dictionary<string, string>(entry.FieldSources), SourceLabel: entry.SourceLabel, SourceUrl: entry.SourceUrl);
            try
            {
                await db.InTransaction(() => logic.Create(body, proposer, entry.RetryKey, false, ct), ct);
            }
            catch (ProblemException refused)
            {
                db.ChangeTracker.Clear();
                report.Refused.Add((entry.Key, refused.Code, refused.Detail));
                // Kept so the schedule does not file the same words every beat. The code only: the detail may quote the entry.
                await db.InTransaction(() => auditor.Record(new AuditEntry(EntryRefused, "agent", agent.Id, AgentKey,
                    $"The proposal door refused the baseline entry {entry.Key}.", After: new { retryKey = entry.RetryKey, code = refused.Code, runId = run.Id },
                    Actor: proposer.Actor), ct), ct);
                continue;
            }
            finally
            {
                // Each entry is committed or rolled back on its own: nothing it tracked is needed after it,
                // and a refused entry's rows must not reach the next save.
                db.ChangeTracker.Clear();
            }
            BaselineReport.Count(report.Filed, entry);
            filed++;
        }
        var closed = JsonSerializer.SerializeToElement(new { runId = run.Id.ToString(), status = "succeeded", counters = new { proposalsSubmitted = filed } });
        await db.InTransaction(() => reports.Apply(run.Id, closed, ct), ct);
    }

    /// <summary>Register every source the baseline names that the registry does not hold by name, through the watch's
    /// own writer, so the watch agents check the pages the baseline's records came from (WAT-01). Returns how many it
    /// registered and each source the writer refused, which stops no other. A name already registered is left exactly as
    /// an editor may have changed it.</summary>
    public async Task<(int Registered, List<(string Name, string Code, string Detail)> Refused)> RegisterSources(string folder, CancellationToken ct)
    {
        var path = Path.Combine(folder, SourcesFile);
        var refused = new List<(string Name, string Code, string Detail)>();
        if (!System.IO.File.Exists(path)) return (0, refused);
        var registered = 0;
        foreach (var spec in Read(path)!["sources"]!.AsArray())
        {
            var name = Str(spec, "name");
            if (await db.Sources.AnyAsync(s => s.Name == name, ct)) continue;
            var authority = spec!["authority"]?.GetValue<string>() ?? "";
            try
            {
                await db.InTransaction(async () =>
                {
                    Guid? authorityId = authority.Length == 0 ? null
                        : await db.Authorities.Where(a => a.Key == authority).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct)
                          ?? throw Problems.Of("unknown_key", $"Not an authority of the library: {authority}. GET /authorities lists the ones a change may name.");
                    await sources.Create(new WatchSourceInput(name, Str(spec, "kind"), spec["url"]?.GetValue<string>(), authorityId, "weekly"), RunActor, ct);
                }, ct);
            }
            catch (ProblemException no)
            {
                db.ChangeTracker.Clear();
                refused.Add((name, no.Code, no.Detail));
                continue;
            }
            registered++;
        }
        return (registered, refused);
    }
}

/// <summary>
/// The baseline's schedule, every LIBRARY_BASELINE_FILING_MINUTES (0 switches it off): registers the
/// sources the baseline names, then files every entry now due, so the duties of an approved instrument
/// and the law an approved duty cites reach the queue without an operator (D-118). It works in a scope
/// of its own: each entry commits by itself, and nothing here waits inside the scheduler's transaction.
/// An entry the door refuses stops nothing and is filed again only when its words change, and a source
/// the registry refuses stops no other.
/// </summary>
internal sealed class LibraryBaselineFiling(IServiceScopeFactory scopes, ProposalsSettings settings, ILogger<LibraryBaselineFiling> log) : IScheduledJob
{
    public string Name => "proposals.library_baseline";
    public TimeSpan Every => TimeSpan.FromMinutes(Math.Max(settings.BaselineFilingMinutes, 1));

    public async Task Run(CancellationToken ct)
    {
        if (settings.BaselineFilingMinutes == 0) return;
        await using var scope = scopes.CreateAsyncScope();
        var baseline = scope.ServiceProvider.GetRequiredService<LibraryBaseline>();
        var (_, sources) = await baseline.RegisterSources(settings.BaselineDir, ct);
        // Counts and codes only: an entry's text never reaches the log.
        if (sources.Count > 0)
            log.LogWarning("Library baseline: the registry refused {Refused} sources ({Codes})", sources.Count,
                string.Join(", ", sources.Select(r => r.Code).Distinct().Order(StringComparer.Ordinal)));
        var report = await baseline.File([], false, false, settings.BaselineDir, ct);
        if (report.Runs > 0)
            log.LogInformation("Library baseline filed {Filed} entries in {Runs} runs; refused {Refused} ({Codes})", report.Filed.Values.Sum(), report.Runs,
                report.Refused.Count, string.Join(", ", report.Refused.Select(r => r.Code).Distinct().Order(StringComparer.Ordinal)));
    }
}

/// <summary>`ComplianceWatch.Api file-library-baseline [--tranche X]... [--dry-run]` (manage.py file_library_baseline):
/// registers the baseline's sources, then files its due entries and says, per tranche, what it filed, what waits, what
/// the library holds, what is open in the queue and what was decided before, then every refusal.</summary>
internal static class LibraryBaselineCommand
{
    private static readonly (string Kind, string Noun)[] Nouns =
    [
        (Kinds.NewInstrument, "instruments"), (Kinds.NewObligation, "duties"), (Kinds.NewInstrumentSummary, "summaries"),
        (Kinds.NewProvision, "provisions"), (Kinds.NewObligationVersion, "corrections"),
    ];

    private const string Usage = "usage: file-library-baseline [--tranche NAME]... [--dry-run]";

    /// <summary>Runs the command and answers its exit code: 0 done, 1 refused, 2 a usage error.</summary>
    public static async Task<int> Run(IServiceProvider services, IReadOnlyList<string> args, TextWriter output, TextWriter errors, CancellationToken ct)
    {
        var only = new List<string>();
        var dryRun = false;
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] == "--dry-run") dryRun = true;
            else if (args[i] == "--tranche" && i + 1 < args.Count) only.Add(args[++i]);
            else if (args[i].StartsWith("--tranche=", StringComparison.Ordinal)) only.Add(args[i]["--tranche=".Length..]);
            else
            {
                errors.WriteLine($"{Usage}\nnot an option: {args[i]}");
                return 2;
            }
        }
        using var scope = services.CreateScope();
        var baseline = scope.ServiceProvider.GetRequiredService<LibraryBaseline>();
        var folder = scope.ServiceProvider.GetRequiredService<ProposalsSettings>().BaselineDir;
        BaselineReport report;
        try
        {
            if (!dryRun)
            {
                var (registered, sources) = await baseline.RegisterSources(folder, ct);
                output.WriteLine($"sources registered: {registered}");
                foreach (var (name, code, detail) in sources) errors.WriteLine($"refused source {name}: {code}: {detail}");
            }
            // An operator asks again for what the door refused before: the schedule never does.
            report = await baseline.File(only, dryRun, true, folder, ct);
        }
        catch (ProblemException refused)
        {
            errors.WriteLine(refused.Detail);
            return 1;
        }
        var verb = dryRun ? "would file" : "filed";
        foreach (var tranche in LibraryBaseline.Tranches(folder).Where(t => only.Count == 0 || only.Contains(t)))
        {
            string Counted(Dictionary<(string, string), int> tally) =>
                string.Join(", ", Nouns.Select(n => $"{tally.GetValueOrDefault((tranche, n.Kind)).ToString(CultureInfo.InvariantCulture)} {n.Noun}"));
            // A duty and a summary wait for their instrument's approval, a provision for its duties', a correction
            // for its duty's and those of the provisions it names.
            output.WriteLine($"{tranche}: {verb} {Counted(report.Filed)}; waiting for an approval: {Counted(report.Waiting)}; "
                + $"already in the library: {Counted(report.Held)}; open in the queue: {Counted(report.Open)}; decided before: {Counted(report.Decided)}");
        }
        foreach (var (key, code, detail) in report.Refused) errors.WriteLine($"refused {key}: {code}: {detail}");
        output.WriteLine($"runs: {report.Runs}, refused: {report.Refused.Count}");
        return 0;
    }
}

/// <summary>Python's `json.dumps(value, sort_keys=True, ensure_ascii=False)`, byte for byte once encoded as UTF-8:
/// `", "` and `": "` between items, keys sorted by code point, every character kept but the quote, the backslash
/// and the controls below U+0020. A fraction is refused: Python would print its float form, which this does not
/// reproduce, and the baseline holds none.</summary>
internal static class PythonJson
{
    public static void Write(StringBuilder json, JsonNode? node)
    {
        switch (node)
        {
            case null:
                json.Append("null");
                break;
            case JsonObject obj:
                json.Append('{');
                var first = true;
                foreach (var (name, value) in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    if (!first) json.Append(", ");
                    first = false;
                    String(json, name);
                    json.Append(": ");
                    Write(json, value);
                }
                json.Append('}');
                break;
            case JsonArray array:
                json.Append('[');
                for (var i = 0; i < array.Count; i++)
                {
                    if (i > 0) json.Append(", ");
                    Write(json, array[i]);
                }
                json.Append(']');
                break;
            default:
                var leaf = node.AsValue();
                switch (leaf.GetValueKind())
                {
                    case JsonValueKind.String: String(json, leaf.GetValue<string>()); break;
                    case JsonValueKind.True: json.Append("true"); break;
                    case JsonValueKind.False: json.Append("false"); break;
                    case JsonValueKind.Null: json.Append("null"); break;
                    default:
                        var raw = leaf.ToJsonString();
                        if (raw.AsSpan().IndexOfAny(".eE") >= 0)
                            throw new InvalidOperationException($"A baseline file holds the fraction {raw}, which the retry key cannot hash as Python does.");
                        json.Append(BigInteger.Parse(raw, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                        break;
                }
                break;
        }
    }

    private static void String(StringBuilder json, string text)
    {
        json.Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"': json.Append("\\\""); break;
                case '\\': json.Append("\\\\"); break;
                case '\n': json.Append("\\n"); break;
                case '\r': json.Append("\\r"); break;
                case '\t': json.Append("\\t"); break;
                case '\b': json.Append("\\b"); break;
                case '\f': json.Append("\\f"); break;
                case < ' ': json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); break;
                default: json.Append(c); break;
            }
        }
        json.Append('"');
    }
}
