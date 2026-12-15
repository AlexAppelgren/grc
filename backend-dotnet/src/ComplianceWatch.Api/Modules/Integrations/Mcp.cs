using System.ComponentModel.DataAnnotations;
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Governance;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using S = ComplianceWatch.Platform.Auth.Permissions.Scopes;

namespace ComplianceWatch.Modules.Integrations;

[Description("A JSON-RPC 2.0 message from the MCP server: a result or an error.")]
public sealed record McpMessage(
    [property: Description("Always 2.0."), AllowedValues("2.0")] string Jsonrpc,
    [property: Description("The request's id, a string or an integer; absent on an error about a message with no usable id."), PublishedAs(typeof(long), typeof(string))] JsonNode? Id = null,
    [property: Description("The answer, on success.")] McpResult? Result = null,
    [property: Description("Why the message was refused.")] McpError? Error = null);

[Description("A JSON-RPC error.")]
public sealed record McpError(
    [property: Description("-32700 parse error, -32600 invalid request, -32601 unknown method, -32602 invalid params, -32020 header mismatch, -32022 unsupported version.")] int Code,
    [property: Description("What went wrong.")] string Message,
    [property: Description("For an unsupported version: the ones supported and the one asked for.")] McpErrorData? Data = null);

[Description("The protocol revisions this server speaks, and the one asked for.")]
public sealed record McpErrorData(
    [property: Description("The supported revisions.")] IReadOnlyList<string> Supported,
    [property: Description("The revision asked for, or null.")] string? Requested);

[Description("The server's name and version.")]
public sealed record McpImplementation([property: Description("The server's name.")] string Name, [property: Description("Its version.")] string Version);

[Description("Whether the tool list can change during a session; it cannot.")]
public sealed record McpToolsCapability([property: Description("Always false.")] bool ListChanged);

[Description("What the server offers: tools.")]
public sealed record McpServerCapabilities([property: Description("The tools capability.")] McpToolsCapability Tools);

[Description("The result's metadata in revision 2026-07-28.")]
public sealed record McpResultMeta(
    [property: JsonPropertyName("io.modelcontextprotocol/serverInfo"), Description("The server.")] McpImplementation ServerInfo);

[Description("One text block of a tool's answer.")]
public sealed record McpTextContent([property: Description("Always text."), AllowedValues("text")] string Type, [property: Description("The JSON the tool answered.")] string Text);

[Description("One argument a tool takes.")]
public sealed record McpToolProperty(
    [property: Description("string or integer."), AllowedValues("string", "integer")] string Type,
    [property: Description("What it is.")] string Description,
    [property: Description("date for a date, or absent."), AllowedValues("date")] string? Format = null,
    [property: Description("The smallest value, or absent.")] int? Minimum = null,
    [property: Description("The largest value, or absent.")] int? Maximum = null,
    [property: Description("The value when not given, or absent.")] int? Default = null);

[Description("The JSON Schema of a tool's arguments.")]
public sealed record McpToolInputSchema(
    [property: Description("Always object."), AllowedValues("object")] string Type,
    [property: Description("The arguments by name.")] IReadOnlyDictionary<string, McpToolProperty> Properties,
    [property: Description("The arguments that must be given.")] IReadOnlyList<string> Required,
    [property: Description("Always false: an undeclared argument is refused.")] bool AdditionalProperties);

[Description("Hints about a tool: every tool here reads, and reads only this server.")]
public sealed record McpToolAnnotations([property: Description("Always true.")] bool ReadOnlyHint, [property: Description("Always false.")] bool OpenWorldHint);

[Description("A tool the credential may call.")]
public sealed record McpTool(
    [property: Description("The tool's name.")] string Name,
    [property: Description("Its title.")] string Title,
    [property: Description("What it does.")] string Description,
    [property: Description("Its arguments.")] McpToolInputSchema InputSchema,
    [property: Description("Its hints.")] McpToolAnnotations Annotations);

[Description("A JSON-RPC result; which fields are present depends on the method.")]
public sealed record McpResult(
    [property: Description("complete, in revision 2026-07-28."), AllowedValues("complete")] string? ResultType = null,
    [property: Description("The revision agreed by initialize.")] string? ProtocolVersion = null,
    [property: Description("The revisions this server speaks, from server/discover.")] IReadOnlyList<string>? SupportedVersions = null,
    [property: Description("What the server offers.")] McpServerCapabilities? Capabilities = null,
    [property: Description("The server, from initialize.")] McpImplementation? ServerInfo = null,
    [property: Description("How to use the server.")] string? Instructions = null,
    [property: Description("The tools, from tools/list.")] IReadOnlyList<McpTool>? Tools = null,
    [property: Description("A tool's answer as one text block.")] IReadOnlyList<McpTextContent>? Content = null,
    [property: Description("A tool's answer: the body its REST route answered."), Component("JsonValue")] JsonNode? StructuredContent = null,
    [property: Description("Whether the tool's route refused the call.")] bool? IsError = null,
    [property: Description("Always 0: do not cache.")] int? TtlMs = null,
    [property: Description("Always private."), AllowedValues("private")] string? CacheScope = null,
    [property: JsonPropertyName("_meta"), Description("The server, in revision 2026-07-28.")] McpResultMeta? Meta = null);

/// <summary>
/// The MCP server the organisation's own agents read through (ACC-05, ADR 0055): one JSON-RPC
/// message per POST, stateless, in revision 2026-07-28 and the earlier 2025-11-25 and
/// 2025-06-18. The body is untrusted and parsed here, so a malformed message gets a JSON-RPC
/// error rather than a 422. tools/call runs the REST route behind the tool with the same
/// caller, so the server adds no read path of its own.
/// </summary>
public sealed partial class McpServer(AppDb db, Caller caller, Platform.Settings settings, EndpointDataSource endpoints)
{
    private static readonly string[] Modern = ["2026-07-28"];
    private static readonly string[] Legacy = ["2025-11-25", "2025-06-18"];
    private static readonly string[] Supported = [.. Modern, .. Legacy];
    private const string MetaVersion = "io.modelcontextprotocol/protocolVersion";
    private const string MetaCapabilities = "io.modelcontextprotocol/clientCapabilities";
    private static readonly HashSet<string> Notifications = ["notifications/initialized", "notifications/cancelled"];
    private const string Instructions = "Reads the shared library of financial regulation, national and EU, in the scope of the agent this credential belongs to, and, where the organisation has allowed it, its own register decisions. Every tool reads; nothing here changes anything. An answer states the scope it was answered in, and a record outside that scope is not found.";
    private static readonly McpImplementation ServerInfo = new("Compliance Watch MCP", "1.0.0");
    private static readonly McpServerCapabilities Capabilities = new(new McpToolsCapability(false));
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private sealed record Route(string Method, string Operation, string[] Query, Dictionary<string, string> Body, string? PathArg = null);

    private sealed record Tool(McpTool Spec, string Scope, Route Route, bool NeedsReach = false);

    private static McpToolProperty Limit(Platform.Settings s) => new("integer",
        $"How many records to return: {s.PageSizeDefault} unless given, {s.PageSizeMax} at most.", Minimum: 1, Maximum: s.PageSizeMax, Default: s.PageSizeDefault);

    private static readonly McpToolProperty Offset = new("integer", "How many records to skip before the page starts.", Minimum: 0, Default: 0);
    private static readonly McpToolProperty AsOf = new("string", "Read the records as they stood on this date, YYYY-MM-DD; today unless given.", Format: "date");

    private static McpTool Spec(string name, string title, string description, Dictionary<string, McpToolProperty> properties, params string[] required) =>
        new(name, title, description, new McpToolInputSchema("object", properties, required, false), new McpToolAnnotations(true, false));

    private Tool[] Tools()
    {
        var limit = Limit(settings);
        return
        [
            new(Spec("search", "Search the library", "Find obligations, provisions and changes in this credential's scope by identifier or by concept, best match first.",
                new() { ["query"] = new("string", "What to look for, in words or as an identifier."), ["limit"] = limit }, "query"),
                S.SearchRead, new("POST", "search", [], new() { ["query"] = "q", ["limit"] = "limit" })),
            new(Spec("list_obligations", "List obligations", "The obligations of the shared library in this credential's scope, ordered by stable key, a page at a time.",
                new() { ["asOf"] = AsOf, ["limit"] = limit, ["offset"] = Offset }),
                S.LibraryRead, new("GET", "listObligations", ["asOf", "limit", "offset"], [])),
            new(Spec("get_obligation", "Read one obligation", "One obligation of the shared library in this credential's scope, by its stable key, with its versions and provenance.",
                new() { ["stableKey"] = new("string", "The obligation's stable key, which never changes."), ["asOf"] = AsOf }, "stableKey"),
                S.LibraryRead, new("GET", "getObligation", ["asOf"], [], PathArg: "stableKey")),
            new(Spec("list_upcoming_changes", "List upcoming changes", "Regulatory changes with a date still ahead, earliest first, as public facts of the shared library.",
                new() { ["limit"] = limit, ["offset"] = Offset }),
                S.UpcomingRead, new("GET", "listUpcoming", ["limit", "offset"], [])),
            new(Spec("list_register_entries", "List the organisation's register decisions", "The organisation's own decisions on the obligations in this credential's scope: whether each applies and why, and its compliance status.",
                new() { ["limit"] = limit, ["offset"] = Offset }),
                S.TenantRead, new("GET", "listRegisterEntries", ["limit", "offset"], []), NeedsReach: true),
            new(Spec("what_applies", "Ask what applies", "Given what is being built, bought or reviewed, the full list of obligations in scope that match, with the scope it was answered in and what that scope could not see.",
                new() { ["description"] = new("string", "What is being built, bought or reviewed, in a few sentences."), ["limit"] = limit, ["offset"] = Offset }, "description"),
                S.LibraryRead, new("POST", "whatApplies", ["limit", "offset"], new() { ["description"] = "description" })),
        ];
    }

    public async Task<(int Status, McpMessage? Message)> Handle(HttpContext http, CancellationToken ct)
    {
        if (caller.Kind != CallerKind.Machine) throw Problems.Of("unauthenticated", "Send the credential of an agent access entry.");
        if (caller.AgentAccessId is null)
            throw new ProblemException(403, "agent_access_only", "The MCP server serves the credential of an agent access entry.");
        var origin = http.Request.Headers.Origin.ToString();
        if (origin.Length > 0 && !string.Equals(origin, settings.AppBaseUrl, StringComparison.OrdinalIgnoreCase))
            return Error(403, null, -32600, "This origin may not call the MCP server.");
        JsonNode? parsed;
        try
        {
            using var reader = new StreamReader(http.Request.Body, new UTF8Encoding(false, true));
            parsed = JsonNode.Parse(await reader.ReadToEndAsync(ct));
        }
        catch (Exception e) when (e is JsonException or DecoderFallbackException)
        {
            return Error(400, null, -32700, "The body is not UTF-8 JSON.");
        }
        if (parsed is JsonArray) return Error(400, null, -32600, "Batches are not accepted; send one message per request.");
        if (parsed is not JsonObject message) return Error(400, null, -32600, "The body is not a JSON-RPC message.");
        var hasId = message.TryGetPropertyValue("id", out var id);
        if (hasId && !ValidId(id)) return Error(400, null, -32600, "The id must be a string or an integer.");
        id = id?.DeepClone();
        var method = message["method"] is JsonValue m && m.TryGetValue(out string? name) ? name : null;
        if (message["jsonrpc"] is not JsonValue v || !v.TryGetValue(out string? rpc) || rpc != "2.0" || method is null)
            return Error(400, hasId ? id : null, -32600, "The body is not a JSON-RPC 2.0 request or notification.");
        var paramsNode = message.TryGetPropertyValue("params", out var p) ? p : new JsonObject();
        if (paramsNode is not JsonObject parameters) return Error(400, hasId ? id : null, -32602, "params must be an object.");
        if (!hasId) return Notifications.Contains(method) ? (202, null) : Error(400, null, -32601, "This notification is not accepted.");
        if (method == "initialize") return Initialize(id, parameters);
        var header = http.Request.Headers["MCP-Protocol-Version"].ToString() is { Length: > 0 } h ? h : null;
        var meta = parameters["_meta"] as JsonObject ?? [];
        if (!meta.TryGetPropertyValue(MetaVersion, out var bodyVersionNode) || bodyVersionNode is null)
        {
            var version = header ?? "2025-03-26";
            if (Modern.Contains(version)) return Error(400, id, -32602, $"params._meta must carry {MetaVersion} and {MetaCapabilities}.");
            if (!Legacy.Contains(version)) return Unsupported(id, header);
            return await LegacyRequest(http, id, method, parameters, ct);
        }
        if (bodyVersionNode is not JsonValue bv || !bv.TryGetValue(out string? bodyVersion)) return Error(400, id, -32602, $"{MetaVersion} must be a string.");
        if (header != bodyVersion) return Error(400, id, -32020, "The MCP-Protocol-Version header does not match the body's protocol version.");
        if (http.Request.Headers["Mcp-Method"].ToString() != method) return Error(400, id, -32020, "The Mcp-Method header does not match the body's method.");
        if (!Modern.Contains(bodyVersion)) return Unsupported(id, bodyVersion);
        if (meta[MetaCapabilities] is not JsonObject) return Error(400, id, -32602, $"params._meta must carry {MetaCapabilities}.");
        return await ModernRequest(http, id, method, parameters, ct);
    }

    private static bool ValidId(JsonNode? id) => id is JsonValue value
        && (value.GetValueKind() == JsonValueKind.String || (value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out long _)));

    private static (int, McpMessage?) Initialize(JsonNode? id, JsonObject parameters)
    {
        if (parameters["protocolVersion"] is not JsonValue pv || !pv.TryGetValue(out string? asked))
            return Error(200, id, -32602, "initialize needs a protocolVersion string.");
        var agreed = Legacy.Contains(asked) ? asked : Legacy[0];
        return (200, new McpMessage("2.0", id, new McpResult(ProtocolVersion: agreed, Capabilities: Capabilities, ServerInfo: ServerInfo, Instructions: Instructions)));
    }

    private async Task<(int, McpMessage?)> ModernRequest(HttpContext http, JsonNode? id, string method, JsonObject parameters, CancellationToken ct)
    {
        var meta = new McpResultMeta(ServerInfo);
        McpResult result;
        switch (method)
        {
            case "server/discover":
                result = new McpResult("complete", SupportedVersions: Supported, Capabilities: Capabilities, Instructions: Instructions, TtlMs: 0, CacheScope: "private", Meta: meta);
                break;
            case "tools/list":
                result = new McpResult("complete", Tools: await Offered(ct), TtlMs: 0, CacheScope: "private", Meta: meta);
                break;
            case "tools/call":
                var (called, refusal) = await Call(http, parameters, modern: true, ct);
                if (called is null) return Error(400, id, -32602, refusal!);
                result = called with { ResultType = "complete", Meta = meta };
                break;
            default:
                return Error(404, id, -32601, "Method not found");
        }
        return (200, new McpMessage("2.0", id, result));
    }

    private async Task<(int, McpMessage?)> LegacyRequest(HttpContext http, JsonNode? id, string method, JsonObject parameters, CancellationToken ct)
    {
        McpResult result;
        switch (method)
        {
            case "ping":
                result = new McpResult();
                break;
            case "tools/list":
                result = new McpResult(Tools: await Offered(ct));
                break;
            case "tools/call":
                var (called, refusal) = await Call(http, parameters, modern: false, ct);
                if (called is null) return Error(200, id, -32602, refusal!);
                result = called;
                break;
            default:
                return Error(200, id, -32601, "Method not found");
        }
        return (200, new McpMessage("2.0", id, result));
    }

    /// <summary>The tools the credential's scopes reach; the register's only when the entry's own reach is on (D-72).</summary>
    private async Task<List<McpTool>> Offered(CancellationToken ct)
    {
        bool? reach = null;
        var offered = new List<McpTool>();
        foreach (var tool in Tools())
        {
            if (!caller.HasScope(tool.Scope)) continue;
            if (tool.NeedsReach && !(reach ??= await db.AgentAccesses.AnyAsync(a => a.Id == caller.AgentAccessId && a.Active && a.TenantReach, ct))) continue;
            offered.Add(tool.Spec);
        }
        return offered;
    }

    /// <summary>
    /// A tools/call: runs the tool's REST route as a request of its own with the same caller,
    /// through the route's own gates, logic and paging. A tool the credential was not offered
    /// is still run, so the route's gate refuses it as over REST. The MCP request's access-log
    /// row takes the tool's name, filters, count and status; the rate is spent once.
    /// </summary>
    private async Task<(McpResult? Result, string? Refusal)> Call(HttpContext http, JsonObject parameters, bool modern, CancellationToken ct)
    {
        var name = parameters["name"] is JsonValue n && n.TryGetValue(out string? s) ? s : null;
        var tool = Tools().FirstOrDefault(t => t.Spec.Name == name);
        if (tool is null) return (null, name is null ? "tools/call needs the name of a tool." : $"Unknown tool: {name}");
        var argumentsNode = parameters.TryGetPropertyValue("arguments", out var a) ? a : new JsonObject();
        if (argumentsNode is not JsonObject arguments) return (null, "arguments must be an object.");
        var (status, body) = await Run(http, tool, arguments, ct);
        if (!modern && body is not JsonObject) body = new JsonObject { ["items"] = body };
        return (new McpResult(Content: [new McpTextContent("text", body?.ToJsonString(Json) ?? "null")], StructuredContent: body, IsError: status >= 400), null);
    }

    private async Task<(int Status, JsonNode? Body)> Run(HttpContext http, Tool tool, JsonObject arguments, CancellationToken ct)
    {
        foreach (var (argument, _) in arguments)
            if (!tool.Spec.InputSchema.Properties.ContainsKey(argument)) return await Refused(argument, "This tool takes no such argument.");
        foreach (var argument in tool.Spec.InputSchema.Required)
            if (!arguments.ContainsKey(argument)) return await Refused(argument, "This argument is required.");
        var query = new Dictionary<string, string?>();
        string? pathValue = null;
        var body = new JsonObject();
        foreach (var (argument, value) in arguments)
        {
            if (tool.Route.Body.TryGetValue(argument, out var field))
            {
                body[field] = value?.DeepClone();
                continue;
            }
            var text = value is JsonValue jv && jv.TryGetValue(out string? str) ? str
                : value is JsonValue num && num.GetValueKind() == JsonValueKind.Number && num.TryGetValue(out long whole) ? whole.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : null;
            if (text is null) return await Refused(argument, "Give a string or a whole number.");
            if (argument == tool.Route.PathArg) pathValue = text;
            else query[argument] = text;
        }
        var endpoint = endpoints.Endpoints.OfType<RouteEndpoint>().FirstOrDefault(e =>
            e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == tool.Route.Operation
            && e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(tool.Route.Method) == true);
        if (endpoint?.RequestDelegate is null) return await Refused(tool.Route.PathArg ?? "arguments", "This is not a key the tool can read by.");

        var inner = new DefaultHttpContext { RequestServices = http.RequestServices, User = http.User };
        inner.Items[typeof(Caller)] = caller;
        inner.Items[AccessLog.ToolCall] = true;
        inner.Request.Method = tool.Route.Method;
        inner.Request.QueryString = QueryString.Create(query);
        inner.Request.ContentType = "application/json";
        var bytes = tool.Route.Body.Count > 0 ? Encoding.UTF8.GetBytes(body.ToJsonString()) : [];
        inner.Request.Body = new MemoryStream(bytes);
        inner.Request.ContentLength = bytes.Length;
        var path = endpoint.RoutePattern.RawText ?? "";
        if (pathValue is not null && endpoint.RoutePattern.Parameters.Count == 1)
        {
            inner.Request.RouteValues[endpoint.RoutePattern.Parameters[0].Name] = pathValue;
            path = RouteParameter().Replace(path, Uri.EscapeDataString(pathValue));
        }
        inner.Request.Path = "/" + path.TrimStart('/');
        inner.SetEndpoint(endpoint);
        var answer = new MemoryStream();
        inner.Response.Body = answer;
        try
        {
            await endpoint.RequestDelegate(inner);
        }
        catch (ProblemException problem)
        {
            answer.SetLength(0);
            await Problems.Write(inner, problem);
        }
        catch (BadHttpRequestException)
        {
            answer.SetLength(0);
            await Problems.Write(inner, new ProblemException(400, "bad_request", "The request could not be read."));
        }
        var parsed = answer.Length == 0 ? null : JsonNode.Parse(answer.ToArray());
        var status = inner.Response.StatusCode;
        var filters = new Dictionary<string, List<string>>(AccessLog.FiltersOf(inner));
        foreach (var (argument, value) in arguments)
            if (tool.Route.Body.TryGetValue(argument, out var field))
                filters[field] = AccessLog.Kept(field, value is JsonValue fv && fv.TryGetValue(out string? fs) ? [fs] : []);
        http.Items[AccessLog.NoteKey] = new AccessLog.Note(tool.Spec.Name, filters, status < 300 ? Count(parsed) : null, status);
        return (status, parsed);
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();

    private static int? Count(JsonNode? body) => body switch
    {
        JsonObject o when o["items"] is JsonArray items => items.Count,
        JsonArray list => list.Count,
        JsonObject => 1,
        _ => null,
    };

    private static async Task<(int, JsonNode?)> Refused(string argument, string message)
    {
        var scratch = new DefaultHttpContext();
        var answer = new MemoryStream();
        scratch.Response.Body = answer;
        await Problems.Write(scratch, new ProblemException(422, "validation_error", "Some fields need attention.")
        {
            Errors = [new FieldError(argument, "invalid", message)],
        });
        return (422, JsonNode.Parse(answer.ToArray()));
    }

    private static (int, McpMessage?) Error(int status, JsonNode? id, int code, string message, McpErrorData? data = null) =>
        (status, new McpMessage("2.0", id, Error: new McpError(code, message, data)));

    private static (int, McpMessage?) Unsupported(JsonNode? id, string? requested) =>
        Error(400, id, -32022, "Unsupported protocol version", new McpErrorData(Supported, requested));
}

public sealed class IntegrationsModule : IModule
{
    public static void AddServices(IServiceCollection services) => services.AddScoped<McpServer>();

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        api.MapPost("/mcp", async (HttpContext http, McpServer server, CancellationToken ct) =>
            {
                var (status, message) = await server.Handle(http, ct);
                return message is null ? Results.StatusCode(status) : TypedResults.Json(message, McpServer.Json, statusCode: status);
            })
            .Ungated(UngatedReason.InLogic)
            .Accepts<JsonObject>("application/json")
            .Produces<McpMessage>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status202Accepted)
            .Produces<McpMessage>(StatusCodes.Status400BadRequest)
            .Produces<McpMessage>(StatusCodes.Status404NotFound)
            .WithTags("Integrations")
            .WithName("mcpMessage")
            .WithSummary("Let a bank's own agent read through the Model Context Protocol")
            .WithDescription("JSON-RPC 2.0 over Streamable HTTP, stateless: one message per POST, no session, no stream. Gated in the logic: only the credential of an agent access entry is served. Revision 2026-07-28 carries its version and client capabilities in `params._meta`, mirrored in the `MCP-Protocol-Version` and `Mcp-Method` headers, which must match (400, -32020); its methods are `server/discover`, `tools/list` and `tools/call`. Revisions 2025-11-25 and 2025-06-18 open with `initialize`, then send `MCP-Protocol-Version`; their methods are `ping`, `tools/list` and `tools/call`, and `notifications/initialized` answers 202. Another revision answers 400 with -32022. The tool list follows the credential's scopes: search needs `search:read`; list_obligations, get_obligation and what_applies `library:read`; list_upcoming_changes `upcoming:read`; list_register_entries `tenant:read` and an entry whose tenant reach is on. `tools/call` runs the REST route behind the tool with the same credential, gates and paging; `structuredContent` is that route's body, and a route's refusal is a result with `isError` true carrying its problem details. A call is one request of the credential's rate, logged under the tool's name. Errors: `unauthenticated` (401) for anything but a machine credential; `agent_access_only` (403) for a machine credential of no agent access entry; `rate_limited` (429); -32700 for a body that is not UTF-8 JSON; -32600 for anything but one JSON-RPC message, or a browser Origin other than the app's (403); -32601 for an unknown method; -32602 for missing or malformed parameters.");
    }
}
