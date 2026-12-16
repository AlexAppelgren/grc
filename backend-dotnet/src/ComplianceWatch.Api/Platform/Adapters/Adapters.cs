using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Storage.V1;
using Google.GenAI;
using Google.GenAI.Types;
using MailKit;
using MailKit.Net.Smtp;
using MimeKit;

namespace ComplianceWatch.Platform.Adapters;

// The outside world behind small interfaces, each with a mock (playbook: adapters). Tests and
// E2E run on the mocks; production refuses them (Settings.Guard). Every model call is logged
// by the caller in ai_generation (AUD-02); the adapters never log prompts or answers.

public sealed record LlmRequest(string Purpose, string System, string Prompt, string? Model = null, float Temperature = 0.2f, int MaxOutputTokens = 2048);
public sealed record LlmResult(string Text, string Model, int InputTokens, int OutputTokens);

public interface ILlm
{
    Task<LlmResult> Generate(LlmRequest request, CancellationToken ct);
    IAsyncEnumerable<string> Stream(LlmRequest request, CancellationToken ct);
}

public interface IEmbedder
{
    string Model { get; }
    /// <summary>One vector per text, EMBEDDING_DIMENSIONS long. taskType is RETRIEVAL_DOCUMENT or RETRIEVAL_QUERY.</summary>
    Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts, string taskType, CancellationToken ct);
}

public sealed record AgentRunStart(Guid RunId, string AgentKey, string AgentResource, string Instructions);

/// <summary>Runs and stops agents deployed on Gemini Enterprise Agent Platform's Agent Runtime (AGT-06). The app stays the scheduler of record.</summary>
public interface IAgentRunner
{
    /// <summary>
    /// Runs the deployed agent on the run the app opened, to the end of its event stream, and
    /// answers the last `cwRunReport` the agent sent (the object inside it), or null when it sent
    /// none. Never called inside a database transaction: a run takes minutes.
    /// </summary>
    Task<JsonElement?> Run(AgentRunStart run, CancellationToken ct);
    Task Interrupt(Guid runId, string agentResource, CancellationToken ct);
}

public sealed record MailMessage(string To, string Subject, string TextBody, string? HtmlBody = null);

public interface IMailer
{
    Task<string> Send(MailMessage message, CancellationToken ct);
}

public interface IObjectStorage
{
    Task Put(string key, Stream content, string contentType, CancellationToken ct);
    Task<Stream> Get(string key, CancellationToken ct);
    Task Delete(string key, CancellationToken ct);
}

public enum ScanVerdict { Clean, Infected }

/// <summary>A scan's answer. The signature names what was found and is set only on an infected file.</summary>
public sealed record ScanResult(ScanVerdict Verdict, string? Signature = null);

public interface IVirusScanner
{
    /// <summary>
    /// Clean or infected. A scanner that cannot be reached, answers late or answers anything
    /// else throws: an error is never a verdict, so the caller tries again.
    /// </summary>
    Task<ScanResult> Scan(Stream content, CancellationToken ct);
}

public static class AdapterRegistration
{
    public static IServiceCollection AddAdapters(this IServiceCollection services, Settings settings)
    {
        if (settings.MockAdapters)
        {
            services.AddSingleton<ILlm, MockLlm>();
            services.AddSingleton<IEmbedder, MockEmbedder>();
            services.AddSingleton<IAgentRunner, MockAgentRunner>();
            services.AddSingleton<IMailer, MockMailer>();
            services.AddSingleton<IVirusScanner, MockScanner>();
        }
        else
        {
            services.AddSingleton(_ => new Client(enterprise: true, project: settings.GcpProject, location: settings.GeminiLocation));
            services.AddSingleton<ILlm, GeminiLlm>();
            services.AddSingleton<IEmbedder, GeminiEmbedder>();
            services.AddHttpClient<IAgentRunner, AgentRuntimeRunner>();
            services.AddSingleton<IMailer, SmtpMailer>();
            services.AddSingleton<IVirusScanner, ClamdScanner>();
        }
        if (settings.StorageBucket.Length > 0) services.AddSingleton<IObjectStorage, GcsStorage>();
        else services.AddSingleton<IObjectStorage, LocalStorage>();
        return services;
    }
}

public sealed class GeminiLlm(Client client, Settings settings) : ILlm
{
    public async Task<LlmResult> Generate(LlmRequest request, CancellationToken ct)
    {
        var model = request.Model ?? settings.GeminiModel;
        var response = await client.Models.GenerateContentAsync(model, request.Prompt, Config(request), ct);
        return new LlmResult(response.Text ?? "", model,
            response.UsageMetadata?.PromptTokenCount ?? 0, response.UsageMetadata?.CandidatesTokenCount ?? 0);
    }

    public async IAsyncEnumerable<string> Stream(LlmRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var chunk in client.Models.GenerateContentStreamAsync(request.Model ?? settings.GeminiModel, request.Prompt, Config(request), ct))
            if (chunk.Text is { Length: > 0 } text) yield return text;
    }

    private static GenerateContentConfig Config(LlmRequest r) => new()
    {
        SystemInstruction = new Content { Parts = [new Part { Text = r.System }] },
        Temperature = r.Temperature,
        MaxOutputTokens = r.MaxOutputTokens,
    };
}

public sealed class GeminiEmbedder(Client client, Settings settings) : IEmbedder
{
    public string Model => settings.EmbeddingModel;

    public async Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts, string taskType, CancellationToken ct)
    {
        var vectors = new List<float[]>(texts.Count);
        foreach (var text in texts) // one call per text: the model takes one input per request
        {
            var response = await Within(settings.EmbeddingTimeoutMs, stop => client.Models.EmbedContentAsync(Model, text,
                new EmbedContentConfig { TaskType = taskType, OutputDimensionality = settings.EmbeddingDimensions }, stop), ct);
            vectors.Add(Normalise(response.Embeddings![0].Values!.Select(v => (float)v).ToArray()));
        }
        return vectors;
    }

    /// <summary>Runs one call to the model with a time limit of its own (EMBEDDING_TIMEOUT_MS): a call that hangs
    /// ends as a TimeoutException rather than holding its caller, and the caller's own cancellation stays a cancellation.</summary>
    internal static async Task<T> Within<T>(int milliseconds, Func<CancellationToken, Task<T>> call, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(milliseconds);
        try
        {
            return await call(limit.Token).WaitAsync(limit.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"The embedding model did not answer within {milliseconds} ms.");
        }
    }

    /// <summary>A truncated Matryoshka embedding is unit length only after normalising; cosine search expects it.</summary>
    internal static float[] Normalise(float[] v)
    {
        var norm = MathF.Sqrt(v.Sum(x => x * x));
        return norm == 0 ? v : v.Select(x => x / norm).ToArray();
    }
}

/// <summary>
/// Runs an agent on Agent Runtime through the deployed ADK app's `:streamQuery` method (class
/// method `async_stream_query`). The message is the run's instructions, a JSON object whose
/// `runId` is the run the app opened (agents-adk/cw_agents/run.py reads it there). The stream
/// is server-sent events, one ADK event per `data:` line; a runtime error frame mid-stream
/// fails the run. Verified 2026-12-15 against docs.cloud.google.com "Use an ADK agent"
/// (docs/plans/Verification_Log.md).
/// </summary>
public sealed class AgentRuntimeRunner(HttpClient http) : IAgentRunner
{
    public async Task<JsonElement?> Run(AgentRunStart run, CancellationToken ct)
    {
        if (run.AgentResource.Split('/') is not { Length: 6 } parts || parts[0] != "projects" || parts[2] != "locations" || parts[4] != "reasoningEngines")
            throw new InvalidOperationException("The agent has no Agent Runtime resource (AGENT_RUNTIME_RESOURCES)");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{parts[3]}-aiplatform.googleapis.com/v1/{run.AgentResource}:streamQuery?alt=sse")
        {
            Content = JsonContent.Create(new
            {
                class_method = "async_stream_query",
                input = new { user_id = $"run-{run.RunId}", message = run.Instructions },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Token(ct));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        JsonElement? report = null;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            var data = line.StartsWith("data:", StringComparison.Ordinal) ? line[5..].Trim() : line.Trim();
            if (data.Length == 0 || data[0] != '{') continue;
            using var frame = JsonDocument.Parse(data);
            if (frame.RootElement.TryGetProperty("error", out _) || frame.RootElement.TryGetProperty("code", out _))
                throw new HttpRequestException("The agent's run ended on a runtime error");
            report = ReportIn(frame.RootElement) ?? report;
        }
        return report;
    }

    /// <summary>The `cwRunReport` an ADK event's text part carries, if any.</summary>
    private static JsonElement? ReportIn(JsonElement evt)
    {
        if (!evt.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object
            || !content.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array) return null;
        foreach (var part in parts.EnumerateArray())
        {
            if (part.ValueKind != JsonValueKind.Object || !part.TryGetProperty("text", out var text) || text.GetString() is not { } body
                || !body.StartsWith("{\"cwRunReport\"", StringComparison.Ordinal)) continue;
            try
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("cwRunReport", out var report)) return report.Clone();
            }
            catch (JsonException)
            {
                // Not a report: the report is the guard's own last event, written as JSON.
            }
        }
        return null;
    }

    public Task Interrupt(Guid runId, string agentResource, CancellationToken ct) =>
        Task.CompletedTask; // the agent reads the run's state at each step and stops itself (AGT-04)

    private static async Task<string> Token(CancellationToken ct)
    {
        var credential = (await GoogleCredential.GetApplicationDefaultAsync(ct)).CreateScoped("https://www.googleapis.com/auth/cloud-platform");
        return await ((ITokenAccess)credential).GetAccessTokenForRequestAsync(cancellationToken: ct);
    }
}

/// <summary>
/// Mail through SEB's relay. A production process requires STARTTLS and sends nothing to a
/// relay that does not offer it: mail names people and what waits for them, so it never
/// travels in clear text. Elsewhere TLS is used when the relay offers it.
/// </summary>
public sealed class SmtpMailer(Settings settings, IHostEnvironment environment) : IMailer
{
    public async Task<string> Send(MailMessage message, CancellationToken ct)
    {
        var mime = new MimeMessage();
        mime.From.Add(MailboxAddress.Parse(settings.MailFrom));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody }.ToMessageBody();
        using var smtp = new SmtpClient();
        var tls = environment.IsProduction() ? MailKit.Security.SecureSocketOptions.StartTls : MailKit.Security.SecureSocketOptions.StartTlsWhenAvailable;
        await smtp.ConnectAsync(settings.SmtpHost, settings.SmtpPort, tls, ct);
        var result = await smtp.SendAsync(mime, ct);
        await smtp.DisconnectAsync(true, ct);
        return result.ResponseText;
    }
}

public sealed class GcsStorage(Settings settings) : IObjectStorage
{
    private readonly StorageClient client = StorageClient.Create();

    public Task Put(string key, Stream content, string contentType, CancellationToken ct) =>
        client.UploadObjectAsync(settings.StorageBucket, key, contentType, content, cancellationToken: ct);

    public async Task<Stream> Get(string key, CancellationToken ct)
    {
        var buffer = new MemoryStream();
        await client.DownloadObjectAsync(settings.StorageBucket, key, buffer, cancellationToken: ct);
        buffer.Position = 0;
        return buffer;
    }

    public Task Delete(string key, CancellationToken ct) => client.DeleteObjectAsync(settings.StorageBucket, key, cancellationToken: ct);
}

/// <summary>Local and test only (Settings.Guard refuses it in production).</summary>
public sealed class LocalStorage(Settings settings) : IObjectStorage
{
    private string Root => settings.LocalStoragePath.Length > 0 ? settings.LocalStoragePath : Path.Combine(Path.GetTempPath(), "cw-storage");

    private string PathOf(string key)
    {
        var full = Path.GetFullPath(Path.Combine(Root, key));
        if (!full.StartsWith(Path.GetFullPath(Root), StringComparison.Ordinal)) throw new ArgumentException("key leaves the storage root", nameof(key));
        return full;
    }

    public async Task Put(string key, Stream content, string contentType, CancellationToken ct)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = System.IO.File.Create(path);
        await content.CopyToAsync(file, ct);
    }

    public Task<Stream> Get(string key, CancellationToken ct) => Task.FromResult<Stream>(System.IO.File.OpenRead(PathOf(key)));

    public Task Delete(string key, CancellationToken ct)
    {
        System.IO.File.Delete(PathOf(key));
        return Task.CompletedTask;
    }
}

/// <summary>
/// clamd's INSTREAM command over TCP (CAS-05, D-101), to the ClamAV sidecar of the worker.
/// The bytes go in chunks of a 4-byte big-endian length and the bytes, ended by a zero length.
/// The answer is one line ending in a NUL: `stream: OK`, `stream: NAME FOUND` or an error.
/// SCANNER_TIMEOUT_SECONDS bounds the connect, the upload, the scan and the answer together.
/// </summary>
public sealed partial class ClamdScanner(Settings settings) : IVirusScanner
{
    /// <summary>The most answer read back. Protocol framing, not policy.</summary>
    private const int MaxReplyBytes = 1024;

    // ClamAV signature names: letters, digits and the punctuation its databases use.
    [GeneratedRegex(@"^stream: ([A-Za-z0-9._:/+-]{1,200})(?:\([0-9a-f]{1,128}:[0-9]{1,20}\))? FOUND\z")]
    private static partial Regex Found();

    public async Task<ScanResult> Scan(Stream content, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.ScannerTimeoutSeconds));
        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(settings.ScannerHost, settings.ScannerPort, deadline.Token);
            await using var net = tcp.GetStream();
            await net.WriteAsync("zINSTREAM\0"u8.ToArray(), deadline.Token);
            var buffer = new byte[64 * 1024];
            int read;
            while ((read = await content.ReadAsync(buffer, deadline.Token)) > 0)
            {
                var size = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(read));
                await net.WriteAsync(size, deadline.Token);
                await net.WriteAsync(buffer.AsMemory(0, read), deadline.Token);
            }
            await net.WriteAsync(new byte[4], deadline.Token);
            var reply = new byte[MaxReplyBytes + 1];
            var length = 0;
            while (length < reply.Length && !reply.AsSpan(0, length).Contains((byte)0)
                   && (read = await net.ReadAsync(reply.AsMemory(length), deadline.Token)) > 0)
                length += read;
            return Parse(reply.AsSpan(0, length));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("The scanner did not answer in time.");
        }
    }

    /// <summary>
    /// The verdict in clamd's answer. Only `stream: OK` is clean and only `stream: NAME FOUND`
    /// is infected. An answer that is cut short, too long, followed by more bytes or of any
    /// other shape (clamd's own errors among them) throws.
    /// </summary>
    public static ScanResult Parse(ReadOnlySpan<byte> reply)
    {
        if (reply.Length is > 1 and <= MaxReplyBytes && reply.IndexOf((byte)0) == reply.Length - 1)
        {
            // A byte outside ASCII decodes to a question mark, which neither shape holds.
            var line = Encoding.ASCII.GetString(reply[..^1]);
            if (line == "stream: OK") return new ScanResult(ScanVerdict.Clean);
            if (Found().Match(line) is { Success: true } found) return new ScanResult(ScanVerdict.Infected, found.Groups[1].Value);
        }
        throw new InvalidDataException("The scanner's answer was neither OK nor FOUND.");
    }
}

// ---------------------------------------------------------------------------- mocks

public sealed partial class MockLlm : ILlm
{
    /// <summary>
    /// The `[mock purpose]` digest, except for a what-applies summary, which cites the
    /// obligations it was given as an answer does, so a journey sees a cited summary (ACC-S13).
    /// </summary>
    public Task<LlmResult> Generate(LlmRequest request, CancellationToken ct) =>
        Task.FromResult(new LlmResult(request.Purpose == "what_applies" ? Grounded(request.Prompt) : $"[mock {request.Purpose}] {Digest(request.Prompt)}", "mock-llm", request.Prompt.Length / 4, 16));

    public async IAsyncEnumerable<string> Stream(LlmRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var word in (request.Purpose == "answer" ? Grounded(request.Prompt) : $"[mock {request.Purpose}] {Digest(request.Prompt)}").Split(' '))
        {
            await Task.Yield();
            yield return word + " ";
        }
    }

    /// <summary>
    /// An answer that rests on what it was given: the first sentence of each numbered passage of
    /// the prompt, ending in its `[n]` marker, so a journey sees a cited answer. A prompt with no
    /// passage gets no statement.
    /// </summary>
    private static string Grounded(string prompt) => string.Join(' ', prompt.Split('\n')
        .Select(line => Passage().Match(line)).Where(m => m.Success)
        .Select(m => $"{FirstSentence().Match(m.Groups[2].Value).Value.Trim()} [{m.Groups[1].Value}]."));

    [GeneratedRegex(@"^\[(\d+)\] (.+)$", RegexOptions.NonBacktracking)] private static partial Regex Passage();
    [GeneratedRegex(@"^[^.]*", RegexOptions.NonBacktracking)] private static partial Regex FirstSentence();

    private static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
}

/// <summary>Deterministic vectors from the text's words, so similar texts land close together in tests.</summary>
public sealed class MockEmbedder(Settings settings) : IEmbedder
{
    public string Model => "mock-embedder";

    public Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts, string taskType, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<float[]>>(texts.Select(Vector).ToList());

    private float[] Vector(string text)
    {
        var v = new float[settings.EmbeddingDimensions];
        foreach (var word in text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var h = BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes(word)), 0);
            v[h % (uint)v.Length] += 1;
        }
        return GeminiEmbedder.Normalise(v);
    }
}

public sealed class MockAgentRunner : IAgentRunner
{
    public List<AgentRunStart> Started { get; } = [];

    /// <summary>What a run reports back; tests script it. By default an agent sends no report.</summary>
    public Func<AgentRunStart, JsonElement?> Report { get; set; } = _ => null;

    public Task<JsonElement?> Run(AgentRunStart run, CancellationToken ct)
    {
        lock (Started) Started.Add(run);
        return Task.FromResult(Report(run));
    }

    public Task Interrupt(Guid runId, string agentResource, CancellationToken ct) => Task.CompletedTask;
}

public sealed class MockMailer : IMailer
{
    public List<MailMessage> Sent { get; } = [];

    public Task<string> Send(MailMessage message, CancellationToken ct)
    {
        lock (Sent) Sent.Add(message);
        return Task.FromResult($"mock-{Guid.NewGuid():N}");
    }
}

/// <summary>Treats the EICAR test string as infected, everything else as clean.</summary>
public sealed class MockScanner : IVirusScanner
{
    public async Task<ScanResult> Scan(Stream content, CancellationToken ct)
    {
        using var reader = new StreamReader(content, leaveOpen: true);
        var text = await reader.ReadToEndAsync(ct);
        return text.Contains("EICAR-STANDARD-ANTIVIRUS-TEST-FILE", StringComparison.Ordinal)
            ? new ScanResult(ScanVerdict.Infected, "Eicar-Test-Signature")
            : new ScanResult(ScanVerdict.Clean);
    }
}
