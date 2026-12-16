using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Modules;
using ComplianceWatch.Modules.Agents;
using ComplianceWatch.Modules.Proposals;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using AgentDecision = ComplianceWatch.Modules.Watch.AgentDecision;

namespace ComplianceWatch.Tests;

/// <summary>
/// The library baseline through the proposal door (ADR 0065, D-118; PRO-01, INV-01, INV-03), as
/// backend/apps/proposals/tests_baseline.py proves it for Django: the command files the entries the
/// library neither holds nor has open as proposals of `library-baseline`, under runs the app runs
/// itself, at most WATCH_RUN_MAX_PROPOSALS (2 here) each; a person approves each one, and the agent can
/// never be that person. Each test writes a baseline folder of its own keys, as the Django tests do; the
/// retry key is checked against the keys Python computed for Fixtures/baseline. The launcher is run
/// here, so these tests run apart from the other classes, beside the agents tests.
/// </summary>
[Collection(nameof(AgentRunsCollection))]
public sealed class BaselineTests(TestApp app)
{
    private const string Source = "https://eur-lex.europa.eu/eli/reg/2099/1/oj";
    private static readonly object Gate = new();
    private static WebApplicationFactory<Program>? host;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ------------------------------------------------------------------ the scenarios

    [Fact]
    public async Task PRO_S16_instruments_file_first_then_their_duties_and_summaries_then_the_law_they_cite_then_the_corrections()
    {
        var tag = Tag();
        var (instrument, duty, provision) = ($"{tag}-reg", $"obl-{tag}", $"{tag}-reg/001");
        var folder = Folder(tag, [Instrument(instrument, Duty(duty, tag))], [Summary(instrument)], [Provision(instrument, duty)], [Correction(duty, provision)]);

        var first = await File(folder);
        Assert.Empty(first.Refused);
        Assert.Equal((1, 4, 1), (Sum(first.Filed), Sum(first.Waiting), first.Runs));
        var filed = await Proposals(tag);
        var proposal = Assert.Single(filed);
        var agent = await AgentId(LibraryBaseline.AgentKey);
        Assert.Equal(("new_instrument", "open", "agent"), (proposal.Kind, proposal.Status, proposal.Origin));
        Assert.Equal((agent, (Guid?)null, (Guid?)null), (proposal.ProposedByAgentId!.Value, proposal.ProposedByUserId, proposal.ProposedByApiKeyId));
        // The duty waits for its instrument, and the run that filed closed as succeeded with its one proposal, in the app and handed to no runner.
        Assert.Equal(1, first.Waiting.GetValueOrDefault((tag, "new_obligation")));
        var run = await app.Db(db => db.AgentRuns.SingleAsync(r => r.Id == proposal.AgentRunId, Ct));
        Assert.Equal((agent, "succeeded", AgentsCore.InApp, 1), (run.AgentId, run.Status, run.ExternalSessionId, AgentsCore.Stats(run.Stats).ProposalsSubmitted));
        var sources = JsonSerializer.Deserialize<Dictionary<string, string>>(proposal.FieldSources)!;
        Assert.Equal(["authority", "inForceFrom", "jurisdiction", "level", "officialRef", "regime", "shortName", "titles.en", "titles.sv"], sources.Keys.Order(StringComparer.Ordinal));
        Assert.All(sources.Values, v => Assert.Equal(Source, v));
        Assert.Equal(1, await ApproveOpen(tag));

        var second = await File(folder);
        Assert.Empty(second.Refused);
        Assert.Equal((2, 2, 1), (Sum(second.Filed), Sum(second.Waiting), Sum(second.Held)));
        Assert.Equal(2, await ApproveOpen(tag));

        // The correction names the provision, so it waits for it as the provision waited for its duty.
        var third = await File(folder);
        Assert.Empty(third.Refused);
        Assert.Equal((1, 1), (third.Filed.GetValueOrDefault((tag, "new_provision")), Sum(third.Waiting)));
        Assert.Equal(1, await ApproveOpen(tag));

        var fourth = await File(folder);
        Assert.Empty(fourth.Refused);
        Assert.Equal(1, fourth.Filed.GetValueOrDefault((tag, "new_obligation_version")));
        var correction = (await Proposals(tag)).Single(p => p.Kind == "new_obligation_version");
        var dutyId = await app.Db(db => db.Obligations.Where(o => o.StableKey == duty).Select(o => o.Id).SingleAsync(Ct));
        Assert.Equal(("obligation", dutyId), (correction.TargetType, correction.TargetId!.Value));
        Assert.StartsWith($"baseline:correction:{duty}:", correction.IdempotencyKey, StringComparison.Ordinal);
        Assert.Equal(1, await ApproveOpen(tag));

        var fifth = await File(folder);
        Assert.Equal((0, 0, 0), (Sum(fifth.Filed), fifth.Runs, Sum(fifth.Waiting)));
        Assert.Equal((4, 1), (Sum(fifth.Held), Sum(fifth.Decided)));
        Assert.Equal(2, await app.Db(db => db.ObligationVersions.CountAsync(v => v.ObligationId == dutyId, Ct)));
        Assert.True(await app.Db(db => db.ObligationProvisions.AnyAsync(l => l.ObligationId == dutyId && l.Provision.StableKey == provision, Ct)));
        Assert.True(await app.Db(db => db.InstrumentSummaries.AnyAsync(s => s.Instrument.StableKey == instrument && s.LanguageId == "en", Ct)));
        // Each text in two languages, as every tranche outside the EU and the United Kingdom has: one row per language.
        Assert.Equal(["en", "sv"], await app.Db(db => db.InstrumentTitles.Where(t => t.Instrument.StableKey == instrument).Select(t => t.LanguageId).Order().ToListAsync(Ct)));
        Assert.Equal(["en", "sv"], await app.Db(db => db.ObligationTitles.Where(t => t.ObligationId == dutyId).Select(t => t.LanguageId).Order().ToListAsync(Ct)));
        Assert.Equal(4, await app.Db(db => db.ObligationSummaries.CountAsync(s => s.Version.ObligationId == dutyId, Ct)));
        Assert.Equal(["en", "sv"], await app.Db(db => db.ProvisionTexts.Where(t => t.Version.Provision.StableKey == provision).Select(t => t.LanguageId).Order().ToListAsync(Ct)));
    }

    [Fact]
    public async Task A_dry_run_writes_nothing_and_an_entry_open_or_decided_is_never_filed_again()
    {
        var tag = Tag();
        var folder = Folder(tag, [Instrument($"{tag}-a"), Instrument($"{tag}-b")]);
        var agent = await AgentId(LibraryBaseline.AgentKey);
        var (runs, audits) = await app.Db(async db => (await db.AgentRuns.CountAsync(r => r.AgentId == agent, Ct), await db.AuditEvents.CountAsync(Ct)));

        var dry = await File(folder, dryRun: true);
        Assert.Equal((2, 0), (Sum(dry.Filed), dry.Runs));
        Assert.Empty(await Proposals(tag));
        Assert.Equal((runs, audits), await app.Db(async db => (await db.AgentRuns.CountAsync(r => r.AgentId == agent, Ct), await db.AuditEvents.CountAsync(Ct))));

        var real = await File(folder);
        Assert.Equal((2, 1), (Sum(real.Filed), real.Runs));
        var again = await File(folder);
        Assert.Equal((0, 2, 0), (Sum(again.Filed), Sum(again.Open), again.Runs));

        var editor = await Editor();
        var a = (await Proposals(tag)).Single(p => p.IdempotencyKey!.StartsWith($"baseline:{tag}-a:", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.OK, (await editor.Client.PostAsJsonAsync($"/api/v1/proposals/{a.Id}/reject", new { rejectionCode = "wrong_fact", note = "Not in the act." }, Ct)).StatusCode);
        Assert.Equal(1, await ApproveOpen(tag));
        var after = await File(folder);
        Assert.Equal((0, 1, 1, 0), (Sum(after.Filed), Sum(after.Decided), Sum(after.Held), after.Runs));
    }

    [Fact]
    public async Task Runs_hold_at_most_the_run_limit_are_closed_with_their_count_and_are_never_handed_to_the_runner()
    {
        var tag = Tag();
        var folder = Folder(tag, [.. Enumerable.Range(1, 5).Select(i => Instrument($"{tag}-{i}"))]);
        var report = await File(folder);
        Assert.Equal((5, 3), (Sum(report.Filed), report.Runs));

        var runIds = (await Proposals(tag)).GroupBy(p => p.AgentRunId!.Value).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal([1, 2, 2], runIds.Values.Order());
        var runs = await app.Db(db => db.AgentRuns.Where(r => runIds.Keys.Contains(r.Id)).ToListAsync(Ct));
        Assert.All(runs, run =>
        {
            Assert.Equal(("succeeded", "manual", AgentsCore.InApp), (run.Status, run.Trigger, run.ExternalSessionId));
            Assert.Equal(((Guid?)null, (Guid?)null), (run.MachinePrincipalId, run.RequestedById));
            Assert.Equal(runIds[run.Id], AgentsCore.Stats(run.Stats).ProposalsSubmitted);
        });
        var opened = await app.Db(db => db.AuditEvents.Where(e => e.Action == "agent_run.opened" && runIds.Keys.Contains(e.SubjectId!.Value)).ToListAsync(Ct));
        Assert.All(opened, e => Assert.Equal(("system", "file_library_baseline"), (e.ActorType, e.ActorLabel)));
        Assert.DoesNotContain(await app.Db(db => db.AuditEvents.Where(e => runIds.Keys.Contains(e.SubjectId!.Value)).Select(e => e.Action).ToListAsync(Ct)), a => a == "agent_run.started");

        // A run still filing is never handed over: the launcher passes it by and it stays open.
        var filing = await InAppRun();
        await Launch();
        Assert.DoesNotContain(Runner().Started, s => s.RunId == filing || runIds.ContainsKey(s.RunId));
        var still = await app.Db(db => db.AgentRuns.SingleAsync(r => r.Id == filing, Ct));
        Assert.Equal(("running", AgentsCore.InApp), (still.Status, still.ExternalSessionId));
        await Close(filing);
    }

    [Fact]
    public async Task An_entry_the_door_refuses_is_reported_with_its_code_and_stops_nothing()
    {
        var tag = Tag();
        var refused = Instrument($"{tag}-b", jurisdiction: "no-such-market");
        var folder = Folder(tag, [Instrument($"{tag}-a"), refused, Instrument($"{tag}-c")]);
        var report = await File(folder);

        var (key, code, detail) = Assert.Single(report.Refused);
        Assert.Equal(($"{tag}-b", "unknown_key"), (key, code));
        Assert.Contains("no-such-market", detail, StringComparison.Ordinal);
        Assert.Equal((2, 2), (Sum(report.Filed), report.Runs));
        var filed = await Proposals(tag);
        Assert.Equal(2, filed.Count);
        Assert.DoesNotContain(filed, p => p.IdempotencyKey!.Contains($"{tag}-b:", StringComparison.Ordinal));
        var runs = await app.Db(db => db.AgentRuns.Where(r => filed.Select(p => p.AgentRunId).Contains(r.Id)).ToListAsync(Ct));
        Assert.Equal([1, 1], runs.Select(r => AgentsCore.Stats(r.Stats).ProposalsSubmitted).Order());
    }

    [Fact]
    public async Task The_schedule_files_a_refused_entry_once_until_its_words_change_and_an_operator_may_ask_again()
    {
        var tag = Tag();
        var good = Instrument($"{tag}-a");
        WebApplicationFactory<Program> Hourly(string folder) => Host.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["LIBRARY_BASELINE_DIR"] = folder, ["LIBRARY_BASELINE_FILING_MINUTES"] = "60" })));
        static async Task Beat(WebApplicationFactory<Program> on)
        {
            using var scope = on.Services.CreateScope();
            await scope.ServiceProvider.GetServices<IScheduledJob>().OfType<LibraryBaselineFiling>().Single().Run(Ct);
        }
        Task<int> RunsSince(DateTime mark) => app.Db(db => db.AgentRuns.CountAsync(r => r.Agent.Key == LibraryBaseline.AgentKey && r.StartedAt > mark, Ct));
        Task<int> Refusals() => app.Db(db => db.Database.SqlQuery<int>(
            $"SELECT count(*)::int AS \"Value\" FROM audit_event WHERE action = {LibraryBaseline.EntryRefused} AND after ->> 'retryKey' LIKE {$"baseline:{tag}-b:%"}").SingleAsync(Ct));

        await using var hourly = Hourly(Folder(tag, [good, Instrument($"{tag}-b", jurisdiction: "no-such-market")]));
        await Beat(hourly);
        Assert.Single(await Proposals(tag));

        // The next beat finds nothing new to file: it opens no run, and the refusal stays recorded once.
        var mark = DateTime.UtcNow;
        await Beat(hourly);
        Assert.Equal((0, 1), (await RunsSince(mark), await Refusals()));

        // An operator asks again, say once the vocabulary holds the market, and sees the refusal.
        var asked = await Command(hourly);
        Assert.Contains($"refused {tag}-b: unknown_key: ", asked.Errors, StringComparison.Ordinal);
        Assert.Contains("runs: 1, refused: 1", asked.Output, StringComparison.Ordinal);
        Assert.Equal(2, await Refusals());

        // In other words it is a new entry, and the schedule files it once more.
        await using var reworded = Hourly(Folder(tag, [good, Instrument($"{tag}-b", jurisdiction: "no-such-place")]));
        mark = DateTime.UtcNow;
        await Beat(reworded);
        Assert.Equal((1, 3), (await RunsSince(mark), await Refusals()));
    }

    [Fact]
    public async Task A_source_the_registry_refuses_stops_no_other_source_and_no_filing()
    {
        var tag = Tag();
        var folder = Folder(tag, [Instrument($"{tag}-reg")], sources:
        [
            new { name = $"Unknown body {tag}", url = "https://eur-lex.europa.eu/oj/direct-access.html", kind = "legal_database", authority = "no-such-authority" },
            new { name = $"Invented feed {tag}", url = "https://eur-lex.europa.eu/oj/direct-access.html", kind = "legal_database", authority = "esma" },
        ]);
        await using var command = Host.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["LIBRARY_BASELINE_DIR"] = folder })));

        var run = await Command(command);
        Assert.Equal(0, run.Code);
        Assert.StartsWith("sources registered: 1\n", run.Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains($"refused source Unknown body {tag}: unknown_key: ", run.Errors, StringComparison.Ordinal);
        Assert.True(await app.Db(db => db.Sources.AnyAsync(s => s.Name == $"Invented feed {tag}", Ct)));
        Assert.False(await app.Db(db => db.Sources.AnyAsync(s => s.Name == $"Unknown body {tag}", Ct)));
        Assert.Single(await Proposals(tag));
    }

    [Fact]
    public async Task The_command_reports_each_tranche_refuses_an_unknown_one_and_registers_the_sources_once()
    {
        var tag = Tag();
        var folder = Folder(tag, [Instrument($"{tag}-reg", Duty($"obl-{tag}", tag))], [Summary($"{tag}-reg")],
            sources: [new { name = $"Invented feed {tag}", url = "https://eur-lex.europa.eu/oj/direct-access.html", kind = "legal_database", authority = "esma" }]);
        await using var command = Host.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["LIBRARY_BASELINE_DIR"] = folder })));

        var unknown = await Command(command, "--dry-run", "--tranche", "nope");
        Assert.Equal(1, unknown.Code);
        Assert.Equal($"No such tranche: nope. Tranches: {tag}.", unknown.Errors.Trim());
        Assert.Equal(2, (await Command(command, "--everything")).Code);

        var dry = await Command(command, "--dry-run");
        Assert.Equal(0, dry.Code);
        Assert.Equal(
            $"{tag}: would file 1 instruments, 0 duties, 0 summaries, 0 provisions, 0 corrections; waiting for an approval: 0 instruments, 1 duties, 1 summaries, 0 provisions, 0 corrections; "
            + "already in the library: 0 instruments, 0 duties, 0 summaries, 0 provisions, 0 corrections; open in the queue: 0 instruments, 0 duties, 0 summaries, 0 provisions, 0 corrections; "
            + "decided before: 0 instruments, 0 duties, 0 summaries, 0 provisions, 0 corrections\nruns: 0, refused: 0",
            dry.Output.Trim().ReplaceLineEndings("\n"));
        Assert.False(await app.Db(db => db.Sources.AnyAsync(s => s.Name == $"Invented feed {tag}", Ct)));

        var real = await Command(command, "--tranche", tag);
        Assert.Equal(0, real.Code);
        Assert.StartsWith("sources registered: 1\n", real.Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains($"{tag}: filed 1 instruments,", real.Output, StringComparison.Ordinal);
        var source = await app.Db(db => db.Sources.Include(s => s.Authority).SingleAsync(s => s.Name == $"Invented feed {tag}", Ct));
        Assert.Equal(("weekly", "esma"), (source.CheckFrequency, source.Authority!.Key));
        var audit = await app.Db(db => db.AuditEvents.SingleAsync(e => e.Action == "source.registered" && e.SubjectId == source.Id, Ct));
        Assert.Equal(("system", "file_library_baseline"), (audit.ActorType, audit.ActorLabel));
        Assert.StartsWith("sources registered: 0\n", (await Command(command)).Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_schedule_registers_the_sources_and_files_what_is_due_without_an_operator_and_zero_switches_it_off()
    {
        var tag = Tag();
        var folder = Folder(tag, [Instrument($"{tag}-reg", Duty($"obl-{tag}", tag))],
            sources: [new { name = $"Invented feed {tag}", url = "https://eur-lex.europa.eu/oj/direct-access.html", kind = "legal_database", authority = "esma" }]);
        WebApplicationFactory<Program> Every(string minutes) => Host.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["LIBRARY_BASELINE_DIR"] = folder, ["LIBRARY_BASELINE_FILING_MINUTES"] = minutes })));
        static async Task<TimeSpan> Beat(WebApplicationFactory<Program> on)
        {
            using var scope = on.Services.CreateScope();
            var job = scope.ServiceProvider.GetServices<IScheduledJob>().OfType<LibraryBaselineFiling>().Single();
            await job.Run(Ct);
            return job.Every;
        }
        Task<bool> Registered() => app.Db(db => db.Sources.AnyAsync(s => s.Name == $"Invented feed {tag}", Ct));

        await using var off = Every("0");
        await Beat(off);
        Assert.Empty(await Proposals(tag));
        Assert.False(await Registered());

        await using var hourly = Every("60");
        Assert.Equal(TimeSpan.FromHours(1), await Beat(hourly));
        Assert.True(await Registered());
        Assert.Equal("new_instrument", Assert.Single(await Proposals(tag)).Kind);
        // Nothing is filed twice while it waits; once a person approved the instrument, its duty follows by itself.
        await Beat(hourly);
        Assert.Single(await Proposals(tag));
        Assert.Equal(1, await ApproveOpen(tag));
        await Beat(hourly);
        Assert.Equal(["new_instrument", "new_obligation"], (await Proposals(tag)).Select(p => p.Kind));
        var run = await app.Db(db => db.AgentRuns.SingleAsync(r => r.Id == db.Proposals.Where(p => p.IdempotencyKey!.Contains(tag) && p.Kind == "new_obligation").Select(p => p.AgentRunId).Single(), Ct));
        Assert.Equal(("succeeded", AgentsCore.InApp), (run.Status, run.ExternalSessionId));
    }

    [Fact]
    public async Task The_retry_key_and_the_sources_are_the_ones_Python_computes()
    {
        // Computed by backend/apps/proposals/baseline.py, load(folder=Fixtures/baseline), whose files hold quotes,
        // backslashes, a tab, newlines, a control character, a character outside the BMP and non-ASCII letters.
        using var scope = Host.Services.CreateScope();
        var entries = scope.ServiceProvider.GetRequiredService<LibraryBaseline>().Load([], Path.Combine(AppContext.BaseDirectory, "Fixtures", "baseline"));
        Assert.Equal(
        [
            "new_instrument baseline:hash-check-reg:f7b1f6d023ea82f4ddba19dbb405cfad",
            "new_obligation baseline:obl-hash-check-tell:9316f7b4d1f7b19bb83332e7fa39158c",
            "new_instrument_summary baseline:hash-check-reg:8dc78402d225dd9b144b1e607142fbb4",
            "new_provision baseline:hash-check-reg/001:f113477007f0d0c37088b4760397d70b",
            "new_obligation_version baseline:correction:obl-hash-check-tell:73cfab9934e04716947fd2dbc993a9c1",
        ], entries.Select(e => $"{e.Kind} {e.RetryKey}"));
        Assert.Equal($"{Source}#art_99", entries[0].FieldSources["inForceFrom"]);
        Assert.Equal(["effectiveFrom", "provisions", "summaries.en"], entries[4].FieldSources.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("2099-07-01", entries[4].Payload["effectiveFrom"]!.GetValue<string>());
        Assert.Equal("Correct obl-hash-check-tell: cite Article 1. The duty did not cite the article it comes from; it does now.", entries[4].Title);
        Assert.False(entries[3].Payload.ContainsKey("heading"));
    }

    [Fact]
    public async Task No_caller_files_under_a_baseline_run_and_the_baseline_agent_never_approves_its_own()
    {
        var run = await InAppRun();
        var baselineAgent = await AgentId(LibraryBaseline.AgentKey);
        var body = new
        {
            kind = "new_instrument", title = "Add an act", agentRunId = run,
            payload = new { key = $"{Tag()}-act", titles = new { en = "An act" }, originalLanguage = "en", shortName = "Act", officialRef = "SFS 2099:1", level = "act", jurisdiction = "se", regime = "regime:payments" },
            fieldSources = new[] { "titles.en", "shortName", "officialRef", "level", "jurisdiction", "regime" }.ToDictionary(f => f, _ => "https://example.test/act"),
            sourceUrl = "https://example.test/act",
        };
        var officer = await PersonClient("compliance_officer");
        Assert.Equal(HttpStatusCode.NotFound, (await officer.PostAsJsonAsync("/api/v1/proposals", body, Ct)).StatusCode);
        var sameAgent = await MachineClient(baselineAgent, Permissions.Scopes.ProposalsWrite, Permissions.Scopes.AgentRunsWrite);
        Assert.Equal(HttpStatusCode.NotFound, (await sameAgent.Client.PostAsJsonAsync("/api/v1/proposals", body, Ct)).StatusCode);
        var otherAgent = await MachineClient(await AgentId("watch-sweeper"), Permissions.Scopes.ProposalsWrite);
        Assert.Equal(HttpStatusCode.NotFound, (await otherAgent.Client.PostAsJsonAsync("/api/v1/proposals", body, Ct)).StatusCode);
        // Nor does the agent's own principal steer the run: it is the app's, not a principal's.
        Assert.Equal(HttpStatusCode.NotFound, (await sameAgent.Client.PatchAsJsonAsync($"/api/v1/agent-runs/{run}", new { status = "failed" }, Ct)).StatusCode);
        await Close(run);

        var tag = Tag();
        await File(Folder(tag, [Instrument($"{tag}-reg")]));
        var proposal = Assert.Single(await Proposals(tag));
        var reviewer = await MachineClient(baselineAgent, Permissions.Scopes.ProposalsReview);
        var decision = new AgentDecision("gemini-test", "1", "The act says so.", [new AiCitation("The act", Source)]);
        var refused = await reviewer.Client.PostAsJsonAsync($"/api/v1/proposals/{proposal.Id}/approve",
            new { decision, agentRunId = await ApiRun(baselineAgent, reviewer.Id) }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("four_eyes_violation", (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        Assert.Equal("open", await app.Db(db => db.Proposals.Where(p => p.Id == proposal.Id).Select(p => p.Status).SingleAsync(Ct)));
    }

    // ------------------------------------------------------------------ the host

    private WebApplicationFactory<Program> Host
    {
        get
        {
            lock (Gate) return host ??= app.WithWebHostBuilder(b =>
            {
                b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["WATCH_RUN_MAX_PROPOSALS"] = "2",
                    // Other classes leave runs of their own in the shared database; a beat still reaches these.
                    ["AGENT_RUNS_PER_BEAT"] = "1000",
                }));
                b.ConfigureTestServices(services =>
                {
                    services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestMachine>(TestMachine.Name, _ => { });
                    services.PostConfigure<PolicySchemeOptions>(EntraAuth.Smart, o =>
                    {
                        var inner = o.ForwardDefaultSelector!;
                        o.ForwardDefaultSelector = http => http.Request.Headers.ContainsKey(TestMachine.Header) ? TestMachine.Name : inner(http);
                    });
                });
            });
        }
    }

    private async Task<BaselineReport> File(string folder, bool dryRun = false)
    {
        using var scope = Host.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<LibraryBaseline>().File([], dryRun, true, folder, Ct);
    }

    private static async Task<(int Code, string Output, string Errors)> Command(WebApplicationFactory<Program> on, params string[] args)
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var code = await LibraryBaselineCommand.Run(on.Services, args, output, errors, Ct);
        return (code, output.ToString(), errors.ToString());
    }

    private static int Sum(Dictionary<(string Tranche, string Kind), int> tally) => tally.Values.Sum();

    private Task<List<Data.Entities.Proposal>> Proposals(string tag) => app.Db(db => db.Proposals
        .Where(p => p.ProposedByAgent!.Key == LibraryBaseline.AgentKey && p.IdempotencyKey!.Contains(tag)).OrderBy(p => p.CreatedAt).ToListAsync(Ct));

    private Task<Guid> AgentId(string key) => app.Db(db => db.Agents.Where(a => a.Key == key).Select(a => a.Id).SingleAsync(Ct));

    private async Task<HttpClient> PersonClient(params string[] roles)
    {
        var person = await app.Person(roles);
        var client = Host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, person.Id.ToString());
        return client;
    }

    /// <summary>A library editor, stepped up, on this class's host.</summary>
    private async Task<Person> Editor()
    {
        var person = await app.Person("library_editor");
        var client = Host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, person.Id.ToString());
        var editor = new Person(person.Id, client, app);
        await editor.StepUp();
        return editor;
    }

    /// <summary>Approves every open proposal of this test's baseline as a person, through the route; answers how many.</summary>
    private async Task<int> ApproveOpen(string tag)
    {
        var editor = await Editor();
        var open = (await Proposals(tag)).Where(p => p.Status == "open").ToList();
        foreach (var proposal in open)
        {
            var approved = await editor.Client.PostAsJsonAsync($"/api/v1/proposals/{proposal.Id}/approve", new { note = "Matches the source." }, Ct);
            Assert.True(approved.StatusCode == HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(Ct));
        }
        return open.Count;
    }

    private async Task<(Guid Id, HttpClient Client)> MachineClient(Guid agent, params string[] scopes)
    {
        var (id, subject) = (Guid.CreateVersion7(), $"{Guid.NewGuid():N}@agents.iam.gserviceaccount.test");
        await app.Db(db => db.Database.ExecuteSqlAsync($"""
            INSERT INTO machine_principal (id, kind, name, issuer, subject, scopes, agent_id, created_at)
            VALUES ({id}, 'agent', 'Test principal', 'google', {subject}, {scopes}, {agent}, now())
            """, Ct));
        var client = Host.CreateClient();
        client.DefaultRequestHeaders.Add(TestMachine.Header, subject);
        return (id, client);
    }

    /// <summary>An open run the machine principal opened itself, for its decisions.</summary>
    private async Task<Guid> ApiRun(Guid agent, Guid machine)
    {
        var (id, empty) = (Guid.CreateVersion7(), "{}");
        await app.Db(db => db.Database.ExecuteSqlAsync($"""
            INSERT INTO agent_run (id, trigger, started_at, status, model, pipeline_version, stats, output_ref, error, idempotency_key, external_session_id, scope, agent_id, machine_principal_id)
            VALUES ({id}, 'api', now(), 'running', '', '', {empty}::jsonb, '', '', '', '', {empty}::jsonb, {agent}, {machine})
            """, Ct));
        return id;
    }

    /// <summary>A run of the baseline agent opened as the command opens one, left open as while it files.</summary>
    private async Task<Guid> InAppRun()
    {
        using var scope = Host.Services.CreateScope();
        var (db, core) = (scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider.GetRequiredService<AgentsCore>());
        var agent = await db.Agents.SingleAsync(a => a.Key == LibraryBaseline.AgentKey, Ct);
        return await db.InTransaction(async () =>
            (await core.Open(new AgentsCore.OpenRequest(await core.Pin(agent, Ct), "manual", LibraryBaseline.RunActor, HandOver: false), Ct)).Id, Ct);
    }

    private async Task Close(Guid run)
    {
        using var scope = Host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDb>().InTransaction(() => scope.ServiceProvider.GetRequiredService<RunReports>().Failed(run, "test over", Ct), Ct);
    }

    private MockAgentRunner Runner() => (MockAgentRunner)Host.Services.GetRequiredService<IAgentRunner>();

    private async Task Launch()
    {
        using (var scope = Host.Services.CreateScope())
            await scope.ServiceProvider.GetServices<IScheduledJob>().OfType<AgentRunLauncher>().Single().Run(Ct);
        await Host.Services.GetRequiredService<AgentRunDrives>().Idle();
    }

    // ------------------------------------------------------------------ the baseline folders

    private static string Tag() => $"bl{Guid.NewGuid():N}"[..14];

    private static object Instrument(string key, object? duty = null, string jurisdiction = "eu") => new
    {
        title = $"Add {key}",
        source = Source,
        sourceLabel = "EUR-Lex, an invented regulation for this test",
        payload = new
        {
            key, titles = new { sv = $"Påhittad förordning {key}", en = $"Invented regulation {key}" }, originalLanguage = "en", isMachine = true, shortName = "Test act", officialRef = $"Regulation (EU) 2099/{key}",
            level = "eu_regulation", jurisdiction, authority = "eu-legislator", regime = "regime:securities", inForceFrom = "2099-01-01",
        },
        obligations = duty is null ? Array.Empty<object>() : [duty],
    };

    private static object Duty(string key, string tag) => new
    {
        title = $"Add the duty: {key}",
        source = Source,
        sourceLabel = "EUR-Lex, an invented regulation for this test, Article 1",
        payload = new
        {
            key, titles = new { sv = $"Informera allmänheten, {tag}", en = $"Tell the public, {tag}" },
            summaries = new { sv = $"Företaget informerar allmänheten enligt {tag}.", en = $"The firm tells the public what it must under {tag}." },
            originalLanguage = "en", isMachine = true, refLabel = "Art. 1", dutyType = "disclosure", terms = new[] { "legal_entity:bank" },
        },
    };

    private static object Summary(string instrument) => new
    {
        key = instrument, source = Source, sourceLabel = "EUR-Lex, the regulation as published",
        text = new { en = $"An invented regulation, {instrument}: a firm tells the public what it must." },
    };

    private static object Provision(string instrument, string duty) => new
    {
        key = $"{instrument}/001", instrument, provisionKind = "article", refLabel = "Art. 1", path = "001", heading = (string?)null,
        texts = new { sv = "Ett företag ska informera allmänheten.", en = "A firm shall tell the public what it must." }, originalLanguage = "en", obligations = new[] { duty },
        source = $"{Source}#art_1", sourceLabel = "EUR-Lex, Article 1, as published in the Official Journal", readOn = "2026-12-15",
    };

    private static object Correction(string duty, string provision) => new
    {
        key = duty, title = $"Correct {duty}: cite Article 1", source = $"{Source}#art_1", sourceLabel = "EUR-Lex, Article 1",
        why = "The duty did not cite the article it comes from.",
        payload = new
        {
            summaries = new { sv = "Företaget informerar allmänheten genast.", en = "The firm tells the public what it must, at once." },
            originalLanguage = "en", isMachine = true, provisions = new[] { provision },
        },
    };

    /// <summary>A baseline folder with one tranche named after the test, and its parts, in a fresh directory.</summary>
    private static string Folder(string tranche, object[] instruments, object[]? summaries = null, object[]? provisions = null,
        object[]? corrections = null, object[]? sources = null)
    {
        var folder = Directory.CreateTempSubdirectory("baseline-").FullName;
        void Write(string path, object body)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllText(path, JsonSerializer.Serialize(body));
        }
        Write(Path.Combine(folder, $"{tranche}.json"), new { tranche, researchedOn = "2026-12-15", instruments });
        if (summaries is not null) Write(Path.Combine(folder, "summaries", $"{tranche}.json"), new { tranche, summaries });
        if (provisions is not null) Write(Path.Combine(folder, "provisions", $"{tranche}.json"), new { tranche, provisions });
        if (corrections is not null) Write(Path.Combine(folder, "corrections", $"{tranche}.json"), new { tranche, obligations = corrections });
        if (sources is not null) Write(Path.Combine(folder, LibraryBaseline.SourcesFile), new { sources });
        return folder;
    }
}
