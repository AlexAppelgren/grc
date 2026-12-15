using System.Text.Json;
using System.Text.Json.Nodes;

namespace ComplianceWatch.Tests;

/// <summary>
/// The published contract is committed as backend-dotnet/openapi.json, and the frontend's types
/// are generated from it. This test fails when the API and the committed file differ; run it with
/// WRITE_OPENAPI=1 (generate-types-seb.sh does) to write the file instead.
/// </summary>
public sealed class OpenApiTests(TestApp app)
{
    private static readonly string Committed = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "openapi.json"));

    [Fact]
    public async Task The_committed_OpenAPI_document_matches_the_API()
    {
        using var client = app.CreateClient();
        var live = Normalise(JsonNode.Parse(await client.GetStringAsync(new Uri("/api/v1/openapi.json", UriKind.Relative), TestContext.Current.CancellationToken))!);
        var text = live.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";
        if (Environment.GetEnvironmentVariable("WRITE_OPENAPI") == "1")
        {
            await File.WriteAllTextAsync(Committed, text, TestContext.Current.CancellationToken);
            return;
        }
        Assert.True(File.Exists(Committed), $"{Committed} is missing: run generate-types-seb.sh");
        Assert.True(text == await File.ReadAllTextAsync(Committed, TestContext.Current.CancellationToken),
            "The API's OpenAPI document differs from backend-dotnet/openapi.json: run generate-types-seb.sh and commit both files.");
    }

    /// <summary>Sorted keys and no servers, so the same code always gives the same bytes.</summary>
    private static JsonNode Normalise(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                var sorted = new JsonObject();
                foreach (var (key, value) in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    if (key == "servers") continue;
                    sorted[key] = value is null ? null : Normalise(value.DeepClone());
                }
                return sorted;
            case JsonArray array:
                return new JsonArray(array.Select(item => item is null ? null : Normalise(item.DeepClone())).ToArray());
            default:
                return node.DeepClone();
        }
    }
}
