using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Tests;

/// <summary>ACC-S7 (backend/apps/integrations/app.md): the MCP server, its transport, its tool list and its tool calls.</summary>
public sealed class IntegrationsTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static object Modern(int id, string method, object? extra = null) => new
    {
        jsonrpc = "2.0",
        id,
        method,
        @params = Merge(extra, new Dictionary<string, object>
        {
            ["_meta"] = new Dictionary<string, object>
            {
                ["io.modelcontextprotocol/protocolVersion"] = "2026-07-28",
                ["io.modelcontextprotocol/clientCapabilities"] = new { },
            },
        }),
    };

    private static Dictionary<string, object> Merge(object? extra, Dictionary<string, object> into)
    {
        if (extra is not null)
            foreach (var p in JsonSerializer.SerializeToElement(extra).EnumerateObject()) into[p.Name] = p.Value;
        return into;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Post(HttpClient client, object message, string? version = "2026-07-28", string? method = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/mcp") { Content = JsonContent.Create(message) };
        if (version is not null) request.Headers.Add("MCP-Protocol-Version", version);
        if (method is not null) request.Headers.Add("Mcp-Method", method);
        var response = await client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, text.Length == 0 ? default : JsonElement.Parse(text));
    }

    [Fact]
    public async Task ACC_S7_the_tool_list_follows_the_credential_and_both_protocol_eras_are_spoken()
    {
        var (client, _, _) = await ExtendedHost.AgentAccess(app, ["library:read", "tenant:read"]);
        var (status, listed) = await Post(client, Modern(1, "tools/list"), method: "tools/list");
        Assert.Equal(HttpStatusCode.OK, status);
        var names = listed.GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
        Assert.Equal(["list_obligations", "get_obligation", "what_applies"], names);
        Assert.Equal("io.modelcontextprotocol/serverInfo", listed.GetProperty("result").GetProperty("_meta").EnumerateObject().Single().Name);

        var (withReach, _, _) = await ExtendedHost.AgentAccess(app, ["tenant:read"], reach: true);
        var reachList = (await Post(withReach, Modern(2, "tools/list"), method: "tools/list")).Body;
        Assert.Equal("list_register_entries", Assert.Single(reachList.GetProperty("result").GetProperty("tools").EnumerateArray()).GetProperty("name").GetString());

        var init = await Post(client, new { jsonrpc = "2.0", id = "a", method = "initialize", @params = new { protocolVersion = "2025-06-18" } }, version: null);
        Assert.Equal("2025-06-18", init.Body.GetProperty("result").GetProperty("protocolVersion").GetString());
        var initialized = await Post(client, new { jsonrpc = "2.0", method = "notifications/initialized" }, version: "2025-06-18");
        Assert.Equal(HttpStatusCode.Accepted, initialized.Status);
        var ping = await Post(client, new { jsonrpc = "2.0", id = 3, method = "ping" }, version: "2025-06-18");
        Assert.Equal(JsonValueKind.Object, ping.Body.GetProperty("result").ValueKind);
    }

    [Fact]
    public async Task ACC_S7_a_malformed_message_gets_its_json_rpc_error_and_only_an_agent_access_credential_is_served()
    {
        var (client, _, _) = await ExtendedHost.AgentAccess(app, ["library:read"]);
        using (var raw = new HttpRequestMessage(HttpMethod.Post, "/api/v1/mcp") { Content = new StringContent("{not json", Encoding.UTF8, "application/json") })
        {
            var parse = await client.SendAsync(raw, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, parse.StatusCode);
            Assert.Equal(-32700, (await parse.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("error").GetProperty("code").GetInt32());
        }
        Assert.Equal(-32600, (await Post(client, new[] { new { jsonrpc = "2.0", id = 1, method = "ping" } })).Body.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(-32020, (await Post(client, Modern(1, "tools/list"), method: "server/discover")).Body.GetProperty("error").GetProperty("code").GetInt32());
        var unsupported = await Post(client, new { jsonrpc = "2.0", id = 1, method = "ping" }, version: "2024-01-01");
        Assert.Equal(-32022, unsupported.Body.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(-32601, (await Post(client, Modern(1, "resources/list"), method: "resources/list")).Body.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(-32602, (await Post(client, Modern(1, "tools/call", new { name = "drop_table" }), method: "tools/call")).Body.GetProperty("error").GetProperty("code").GetInt32());

        var person = await app.Person("admin");
        var refused = await Post(person.Client, Modern(1, "tools/list"), method: "tools/list");
        Assert.Equal(HttpStatusCode.Unauthorized, refused.Status);
    }

    [Fact]
    public async Task ACC_S7_a_tool_call_with_a_wrong_argument_is_a_tool_error_the_model_can_correct_and_the_message_is_logged()
    {
        var (client, machineId, _) = await ExtendedHost.AgentAccess(app, ["library:read"]);
        var (status, body) = await Post(client, Modern(7, "tools/call", new { name = "get_obligation", arguments = new { asOf = "2026-01-01" } }), method: "tools/call");
        Assert.Equal(HttpStatusCode.OK, status);
        var result = body.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Equal("validation_error", result.GetProperty("structuredContent").GetProperty("code").GetString());
        Assert.Equal("stableKey", result.GetProperty("structuredContent").GetProperty("errors")[0].GetProperty("field").GetString());

        var row = await app.Db(db => db.AgentAccessCalls.SingleAsync(c => c.MachinePrincipalId == machineId, Ct));
        // As in Django, a call refused before its route runs is logged as the MCP message, not the tool.
        Assert.Equal("mcpMessage", row.Tool);
        Assert.Equal(200, row.Status);
    }
}
