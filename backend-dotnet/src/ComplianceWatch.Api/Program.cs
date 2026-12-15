using System.Text.Json;
using System.Text.Json.Serialization;
using ComplianceWatch.Data;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging.Console;

// One image, six commands (docs/seb/SPEC.md section 8):
//   ComplianceWatch.Api            the API (Cloud Run service "api")
//   ComplianceWatch.Api worker     the outbox and the schedules (Cloud Run service "worker")
//   ComplianceWatch.Api migrate    applies db/migrations as the migrator (Cloud Run job "migrate")
//   ComplianceWatch.Api file-library-baseline [--tranche NAME]... [--dry-run]
//                                  files the library baseline as proposals for review, as the
//                                  app's own role (Cloud Run job "file-library-baseline", D-118)
//   ComplianceWatch.Api reindex-library
//                                  rebuilds the search index from the library, after a seed or a
//                                  change to how a chunk is built; the worker embeds what it owes
//   ComplianceWatch.Api fetch-source URL [--summary]
//                                  prints what the source gateway hands an agent for one address,
//                                  through the same allowlist, proxy and content screen; it reads
//                                  no database and stores nothing (ADR 0077)
// and one for the E2E stack only, refused unless E2E_MODE is on outside production, and absent
// from the deployed image (the Dockerfile publishes with -p:E2ESeed=false):
//   ComplianceWatch.Api seed-e2e   writes the journeys' data (Seed/E2ESeed.cs)
const string Baseline = "file-library-baseline";
const string Reindex = "reindex-library";
const string FetchSource = ComplianceWatch.Modules.Agents.FetchSourceCommand.Name;
var command = args.FirstOrDefault(a => a is "api" or "worker" or "migrate" or "seed-e2e" or Baseline or Reindex or FetchSource) ?? "api";
// The baseline's and the fetch's options are their own, never configuration.
var builder = WebApplication.CreateBuilder(command is Baseline or FetchSource ? [] : args.Where(a => a != command).ToArray());
var settings = Settings.Load(builder.Configuration);
settings.GuardProcess(command);

if (command == "migrate")
{
    var applied = await Migrator.Migrate(settings.MigratorDatabaseUrl, settings.DbIamAuth, serverCa: settings.DbServerCa);
    Console.WriteLine(applied.Count == 0 ? "migrate: nothing to apply" : $"migrate: applied {string.Join(", ", applied)}");
    return;
}

if (command == "seed-e2e")
{
#if E2E_SEED
    var counts = await ComplianceWatch.Seed.E2ESeed.Run(settings, TimeProvider.System, builder.Configuration);
    Console.WriteLine($"seed-e2e: {string.Join(", ", counts.Select(c => $"{c.Key} {c.Value}"))}");
#else
    // The image that is deployed is built without the seed and its test people (Dockerfile).
    Console.Error.WriteLine("seed-e2e: this build carries no journey seed.");
    Environment.ExitCode = 2;
#endif
    return;
}

builder.Logging.ClearProviders();
// Structured JSON on stdout: Cloud Logging reads it. A person's name and id at most, tenant content never.
// fetch-source prints one JSON document and nothing else: its reason code says what a log line would.
if (command != FetchSource) builder.Logging.AddConsole(o => o.FormatterName = CloudLogFormatter.Name).AddConsoleFormatter<CloudLogFormatter, ConsoleFormatterOptions>();
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();
builder.Services.AddAppDb(settings);
builder.Services.AddScoped<Auditor>();
builder.Services.AddScoped<WriteTransactionFilter>();
builder.Services.AddKeyRing(settings);
builder.Services.AddEntraAuth(settings);
builder.Services.AddAdapters(settings);
builder.Services.AddModules();
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.RespectNullableAnnotations = true;
    // Numbers are numbers: the web defaults also read "5" as 5, which publishes every integer
    // as integer-or-string in the contract.
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    // A field the contract does not name is refused (bad_request), as the Django schemas
    // refused extra fields: a typo never passes silently at the boundary.
    o.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
});
builder.Services.AddOpenApi(o => o.AddSchemaTransformer<ContractSchemaTransformer>().AddDocumentTransformer((doc, _, _) =>
{
    doc.Info.Title = "Compliance Watch API";
    doc.Info.Version = "1";
    return Task.CompletedTask;
}));
builder.Services.AddOptions<ForwardedHeadersOptions>().Configure<Settings>((o, s) =>
{
    // Cloud Run sits behind Google's front end, which sets X-Forwarded-For and -Proto. With
    // FORWARDED_TRUSTED_NETWORKS they count only from a peer in those ranges, and every hop in
    // them is walked past to the client. Without it they count from any peer, one hop deep.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    foreach (var network in s.ForwardedTrustedNetworks) o.KnownIPNetworks.Add(network);
    if (s.ForwardedTrustedNetworks.Count > 0) o.ForwardLimit = null;
});
if (command == "worker")
{
    builder.Services.AddWorker();
    // The source gateway's fetcher (ADR 0077): the worker alone goes out for an agent's page.
    builder.Services.AddHostedService(sp => sp.GetRequiredService<ComplianceWatch.Modules.Agents.SourceFetcher>());
}

var app = builder.Build();
if (command == FetchSource)
{
    Environment.ExitCode = await ComplianceWatch.Modules.Agents.FetchSourceCommand.Run(
        app.Services, args.SkipWhile(a => a != FetchSource).Skip(1).ToList(), Console.Out, Console.Error, CancellationToken.None);
    return;
}
await DbRoleGuard.Check(app.Services.GetRequiredService<Npgsql.NpgsqlDataSource>());
// The source gateway's settings guard a trust boundary, so a bad one stops the boot, in the api too.
_ = app.Services.GetRequiredService<ComplianceWatch.Modules.Agents.FetchSettings>();

if (command == Baseline)
{
    Environment.ExitCode = await ComplianceWatch.Modules.Proposals.LibraryBaselineCommand.Run(
        app.Services, args.SkipWhile(a => a != Baseline).Skip(1).ToList(), Console.Out, Console.Error, CancellationToken.None);
    return;
}

if (command == Reindex)
{
    Environment.ExitCode = await ComplianceWatch.Modules.Search.ReindexLibraryCommand.Run(app.Services, Console.Out, CancellationToken.None);
    return;
}

app.UseForwardedHeaders();
app.UseRequestIdAndTiming(settings);
app.UseProblems();
app.UseRequestBodyLimit();
app.UseSameOriginWrites(settings);
app.UseAuthentication();
app.UseCallers();
app.MapHealth(settings);
app.MapOpenApi("/api/v1/openapi.json");

var api = app.MapGroup("/api/v1").AddEndpointFilter<WriteTransactionFilter>();
api.MapAuthEndpoints(settings);
api.MapModules();

await app.RunAsync();

/// <summary>Visible to the tests' WebApplicationFactory.</summary>
public partial class Program;
