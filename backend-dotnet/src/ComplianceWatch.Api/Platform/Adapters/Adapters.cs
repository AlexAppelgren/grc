using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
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

/// <summary>Starts and stops runs of agents deployed on Gemini Enterprise Agent Platform's Agent Runtime (AGT-06). The app stays the scheduler of record.</summary>
public interface IAgentRunner
{
    Task Start(AgentRunStart run, CancellationToken ct);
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

public interface IVirusScanner
{
    Task<ScanVerdict> Scan(Stream content, CancellationToken ct);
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
            var response = await client.Models.EmbedContentAsync(Model, text,
                new EmbedContentConfig { TaskType = taskType, OutputDimensionality = settings.EmbeddingDimensions }, ct);
            vectors.Add(Normalise(response.Embeddings![0].Values!.Select(v => (float)v).ToArray()));
        }
        return vectors;
    }

    /// <summary>A truncated Matryoshka embedding is unit length only after normalising; cosine search expects it.</summary>
    internal static float[] Normalise(float[] v)
    {
        var norm = MathF.Sqrt(v.Sum(x => x * x));
        return norm == 0 ? v : v.Select(x => x / norm).ToArray();
    }
}

/// <summary>
/// Starts a run on Agent Runtime by calling the deployed agent's streamQuery method with the
/// run id and the instructions; the agent then works through the agent API with its own
/// identity and closes the run itself. Verify the method name against the deployed ADK
/// version before go-live (docs/plans/Verification_Log.md).
/// </summary>
public sealed class AgentRuntimeRunner(HttpClient http, Settings settings) : IAgentRunner
{
    public async Task Start(AgentRunStart run, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{Region(run.AgentResource)}-aiplatform.googleapis.com/v1/{run.AgentResource}:query")
        {
            Content = JsonContent.Create(new
            {
                class_method = "async_create_session",
                input = new { user_id = $"run-{run.RunId}", state = new { run_id = run.RunId, agent_key = run.AgentKey, instructions = run.Instructions } },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await Token(ct));
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    public Task Interrupt(Guid runId, string agentResource, CancellationToken ct) =>
        Task.CompletedTask; // the agent reads the run's state at each step and stops itself (AGT-04)

    private static string Region(string resource) => resource.Split('/')[3];

    private async Task<string> Token(CancellationToken ct)
    {
        _ = settings;
        var credential = (await GoogleCredential.GetApplicationDefaultAsync(ct)).CreateScoped("https://www.googleapis.com/auth/cloud-platform");
        return await ((ITokenAccess)credential).GetAccessTokenForRequestAsync(cancellationToken: ct);
    }
}

public sealed class SmtpMailer(Settings settings) : IMailer
{
    public async Task<string> Send(MailMessage message, CancellationToken ct)
    {
        var mime = new MimeMessage();
        mime.From.Add(MailboxAddress.Parse(settings.MailFrom));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody }.ToMessageBody();
        using var smtp = new SmtpClient();
        await smtp.ConnectAsync(settings.SmtpHost, settings.SmtpPort, MailKit.Security.SecureSocketOptions.StartTlsWhenAvailable, ct);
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

/// <summary>clamd's INSTREAM command over TCP (CAS-05, D-101). The scanner runs as an internal Cloud Run service.</summary>
public sealed class ClamdScanner(Settings settings) : IVirusScanner
{
    public async Task<ScanVerdict> Scan(Stream content, CancellationToken ct)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(settings.ScannerHost, settings.ScannerPort, ct);
        await using var net = tcp.GetStream();
        await net.WriteAsync("zINSTREAM\0"u8.ToArray(), ct);
        var buffer = new byte[64 * 1024];
        int read;
        while ((read = await content.ReadAsync(buffer, ct)) > 0)
        {
            var size = BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(read));
            await net.WriteAsync(size, ct);
            await net.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        await net.WriteAsync(new byte[4], ct);
        using var reader = new StreamReader(net, Encoding.ASCII);
        var reply = await reader.ReadToEndAsync(ct);
        return reply.TrimEnd('\0', '\n').EndsWith("OK", StringComparison.Ordinal) ? ScanVerdict.Clean : ScanVerdict.Infected;
    }
}

// ---------------------------------------------------------------------------- mocks

public sealed class MockLlm : ILlm
{
    public Task<LlmResult> Generate(LlmRequest request, CancellationToken ct) =>
        Task.FromResult(new LlmResult($"[mock {request.Purpose}] {Digest(request.Prompt)}", "mock-llm", request.Prompt.Length / 4, 16));

    public async IAsyncEnumerable<string> Stream(LlmRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var word in $"[mock {request.Purpose}] {Digest(request.Prompt)}".Split(' '))
        {
            await Task.Yield();
            yield return word + " ";
        }
    }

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

    public Task Start(AgentRunStart run, CancellationToken ct)
    {
        lock (Started) Started.Add(run);
        return Task.CompletedTask;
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
    public async Task<ScanVerdict> Scan(Stream content, CancellationToken ct)
    {
        using var reader = new StreamReader(content, leaveOpen: true);
        var text = await reader.ReadToEndAsync(ct);
        return text.Contains("EICAR-STANDARD-ANTIVIRUS-TEST-FILE", StringComparison.Ordinal) ? ScanVerdict.Infected : ScanVerdict.Clean;
    }
}
