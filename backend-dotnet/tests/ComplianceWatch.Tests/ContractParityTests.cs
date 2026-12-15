using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ComplianceWatch.Tests;

/// <summary>
/// The SEB edition publishes the same contract as the Django API, so the frontend type-checks
/// against types generated from either. This test compares Django's committed /openapi.json with
/// the live .NET document: for every operation id both have, the method and path, the parameters,
/// the request body and the responses; for every component schema both have, the property names,
/// which are required (a field with a default counts as required, as the generated types read it), the types, nullability and enum values ($refs are compared by name; where
/// only Django names a schema, that is a difference, and both sides are compared resolved). Descriptions, examples, formats and bounds are not
/// compared. Path parameter names are compared without case or underscores, since only the URL
/// is on the wire. Every difference the SEB edition makes on purpose, and every Django operation
/// it dropped, is listed with its reason in contract-parity.allow; anything else fails, and so does
/// a listed line that no longer matches a difference.
/// </summary>
public sealed class ContractParityTests(TestApp app)
{
    private static readonly string Backend = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public async Task The_contract_matches_Djangos_except_the_listed_differences()
    {
        var ct = TestContext.Current.CancellationToken;
        var django = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(Backend, "..", "openapi.json"), ct))!.AsObject();
        using var client = app.CreateClient();
        var dotnet = JsonNode.Parse(await client.GetStringAsync(new Uri("/api/v1/openapi.json", UriKind.Relative), ct))!.AsObject();

        var differences = new ContractDiff(django, dotnet).Run();
        var allowed = (await File.ReadAllLinesAsync(Path.Combine(Backend, "contract-parity.allow"), ct))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(Allowed.Parse)
            .ToList();

        var unexplained = differences.Where(d => !allowed.Any(a => a.Matches(d))).ToList();
        var stale = allowed.Where(a => !differences.Any(a.Matches)).Select(a => a.Pattern).ToList();
        Assert.True(unexplained.Count == 0 && stale.Count == 0,
            $"{unexplained.Count} difference(s) from Django's contract not in contract-parity.allow:\n  "
            + string.Join("\n  ", unexplained)
            + $"\n{stale.Count} line(s) in contract-parity.allow that match no difference any more:\n  "
            + string.Join("\n  ", stale));
    }

    /// <summary>One allowlist line: a difference (a * matches any text) and, after " # ", why it is on purpose.</summary>
    private sealed record Allowed(string Pattern, Regex Regex)
    {
        public static Allowed Parse(string line)
        {
            var at = line.IndexOf(" # ", StringComparison.Ordinal);
            Assert.True(at > 0 && line[(at + 3)..].Trim().Length > 0, $"contract-parity.allow: every line needs ' # ' and a reason: {line}");
            var pattern = line[..at].Trim();
            return new Allowed(pattern, new Regex("^" + string.Join(".*", pattern.Split('*').Select(Regex.Escape)) + "$", RegexOptions.CultureInvariant));
        }

        public bool Matches(string difference) => Regex.IsMatch(difference);
    }
}

/// <summary>Lists the differences between two OpenAPI documents, one line each, in a stable order.</summary>
internal sealed class ContractDiff(JsonObject django, JsonObject dotnet)
{
    private readonly List<string> found = [];

    public List<string> Run()
    {
        var ours = Operations(dotnet);
        foreach (var (id, theirs) in Operations(django).OrderBy(o => o.Key, StringComparer.Ordinal))
        {
            if (ours.TryGetValue(id, out var op)) CompareOperation($"operation {id}", theirs, op);
            else found.Add($"operation {id}: only in Django");
        }
        var djangoSchemas = Schemas(django);
        var dotnetSchemas = Schemas(dotnet);
        foreach (var name in djangoSchemas.Keys.Intersect(dotnetSchemas.Keys).Order(StringComparer.Ordinal))
            Compare($"schema {name}", djangoSchemas[name], dotnetSchemas[name]);
        return found;
    }

    private sealed record Operation(string Method, string Path, JsonObject Body);

    private static Dictionary<string, Operation> Operations(JsonObject doc)
    {
        var result = new Dictionary<string, Operation>(StringComparer.Ordinal);
        foreach (var (path, item) in doc["paths"]!.AsObject())
            foreach (var (method, op) in item!.AsObject())
                if (op is JsonObject body && body["operationId"]?.GetValue<string>() is { } id)
                    result[id] = new Operation(method.ToUpperInvariant(), PathKey(path), body);
        return result;
    }

    private static Dictionary<string, JsonNode> Schemas(JsonObject doc) =>
        doc["components"]?["schemas"]?.AsObject().ToDictionary(p => p.Key, p => p.Value!, StringComparer.Ordinal) ?? [];

    /// <summary>The URL template with its parameter names folded, so {entry_id} and {entryId} read alike.</summary>
    private static string PathKey(string path) => Regex.Replace(path, @"\{([^}]+)\}", m => "{" + Fold(m.Groups[1].Value) + "}");

    private static string Fold(string name) => name.Replace("_", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal).ToLowerInvariant();

    private void CompareOperation(string where, Operation theirs, Operation ours)
    {
        if (theirs.Method != ours.Method || theirs.Path != ours.Path)
            found.Add($"{where}: route: Django {theirs.Method} {theirs.Path}, .NET {ours.Method} {ours.Path}");

        var theirParams = Parameters(theirs.Body);
        var ourParams = Parameters(ours.Body);
        foreach (var key in theirParams.Keys.Union(ourParams.Keys).Order(StringComparer.Ordinal))
        {
            var at = $"{where} parameter {key}";
            if (!ourParams.TryGetValue(key, out var ourParam)) { found.Add($"{at}: only in Django"); continue; }
            if (!theirParams.TryGetValue(key, out var theirParam)) { found.Add($"{at}: only in .NET"); continue; }
            Flag(at, "required", Bool(theirParam["required"]), Bool(ourParam["required"]));
            Compare(at, theirParam["schema"], ourParam["schema"]);
        }

        CompareContent($"{where} request body", theirs.Body["requestBody"], ours.Body["requestBody"]);

        var theirResponses = theirs.Body["responses"]?.AsObject() ?? [];
        var ourResponses = ours.Body["responses"]?.AsObject() ?? [];
        foreach (var status in theirResponses.Select(r => r.Key).Union(ourResponses.Select(r => r.Key)).Order(StringComparer.Ordinal))
            CompareContent($"{where} response {status}", theirResponses[status], ourResponses[status]);
    }

    private static Dictionary<string, JsonObject> Parameters(JsonObject op) =>
        (op["parameters"]?.AsArray() ?? []).Select(p => p!.AsObject()).ToDictionary(
            p => p["in"]!.GetValue<string>() is var place and not "query"
                ? $"{place} {Fold(p["name"]!.GetValue<string>())}"
                : $"query {p["name"]!.GetValue<string>()}",
            StringComparer.Ordinal);

    /// <summary>A request body or a response: present on both, the same media types, the same schema for each.</summary>
    private void CompareContent(string where, JsonNode? theirs, JsonNode? ours)
    {
        if (theirs is null && ours is null) return;
        if (ours is null) { found.Add($"{where}: only in Django"); return; }
        if (theirs is null) { found.Add($"{where}: only in .NET"); return; }
        var theirContent = theirs["content"]?.AsObject() ?? [];
        var ourContent = ours["content"]?.AsObject() ?? [];
        foreach (var media in theirContent.Select(c => c.Key).Union(ourContent.Select(c => c.Key)).Order(StringComparer.Ordinal))
        {
            if (!ourContent.ContainsKey(media)) found.Add($"{where} {media}: only in Django");
            else if (!theirContent.ContainsKey(media)) found.Add($"{where} {media}: only in .NET");
            else Compare($"{where} {media}", theirContent[media]?["schema"], ourContent[media]?["schema"]);
        }
    }

    /// <summary>Compares two schemas: nullability, the type (a $ref by its name), enum values, and items, properties or map values in turn.</summary>
    private void Compare(string where, JsonNode? theirs, JsonNode? ours)
    {
        var (theirCore, theirNullable) = Core(theirs);
        var (ourCore, ourNullable) = Core(ours);
        // A schema that admits any value admits null already.
        if (!IsAny(theirCore, django) && !IsAny(ourCore, dotnet)) Flag(where, "nullable", theirNullable, ourNullable);

        var theirRef = RefName(theirCore);
        var ourRef = RefName(ourCore);
        if (theirRef is not null && ourRef is not null)
        {
            if (theirRef != ourRef) found.Add($"{where}: type: Django {theirRef}, .NET {ourRef}");
            return;
        }
        if (theirRef is not null)
        {
            found.Add($"{where}: type: Django {theirRef}, .NET unnamed");
            Compare(where, Resolve(django, theirRef), ourCore);
            return;
        }
        if (ourRef is not null) { Compare(where, theirCore, Resolve(dotnet, ourRef)); return; }

        var theirMembers = Members(theirCore);
        var ourMembers = Members(ourCore);
        if (theirMembers is not null || ourMembers is not null)
        {
            var theirText = Describe(theirMembers, theirCore);
            var ourText = Describe(ourMembers, ourCore);
            if (theirText != ourText) found.Add($"{where}: type: Django {theirText}, .NET {ourText}");
            return;
        }

        var theirEnum = Enum(theirCore);
        var ourEnum = Enum(ourCore);
        if (theirEnum != ourEnum) found.Add($"{where}: enum: Django {theirEnum ?? "none"}, .NET {ourEnum ?? "none"}");

        var theirType = TypeOf(theirCore);
        var ourType = TypeOf(ourCore);
        if (theirType != ourType)
        {
            found.Add($"{where}: type: Django {theirType}, .NET {ourType}");
            return;
        }
        if (theirType == "array") Compare($"{where}[]", theirCore?["items"], ourCore?["items"]);
        if (theirType != "object") return;

        var theirProps = theirCore?["properties"]?.AsObject() ?? [];
        var ourProps = ourCore?["properties"]?.AsObject() ?? [];
        var theirRequired = Required(theirCore);
        var ourRequired = Required(ourCore);
        foreach (var name in theirProps.Select(p => p.Key).Union(ourProps.Select(p => p.Key)).Order(StringComparer.Ordinal))
        {
            var at = $"{where}.{name}";
            if (!ourProps.ContainsKey(name)) { found.Add($"{at}: only in Django"); continue; }
            if (!theirProps.ContainsKey(name)) { found.Add($"{at}: only in .NET"); continue; }
            Flag(at, "required", theirRequired.Contains(name) || HasDefault(theirProps[name]), ourRequired.Contains(name) || HasDefault(ourProps[name]));
            Compare(at, theirProps[name], ourProps[name]);
        }
        var theirMap = MapValues(theirCore);
        var ourMap = MapValues(ourCore);
        if (theirMap is not null || ourMap is not null)
        {
            if (theirMap is null || ourMap is null) found.Add($"{where}{{}}: map values only in {(theirMap is null ? ".NET" : "Django")}");
            else Compare($"{where}{{}}", theirMap, ourMap);
        }
    }

    private void Flag(string where, string what, bool theirs, bool ours)
    {
        if (theirs != ours) found.Add($"{where}: {what}: Django {(theirs ? "yes" : "no")}, .NET {(ours ? "yes" : "no")}");
    }

    /// <summary>The schema without its null alternative and without a one-member allOf wrapper, and whether null was allowed.</summary>
    private static (JsonNode? Core, bool Nullable) Core(JsonNode? schema)
    {
        var nullable = false;
        while (schema is JsonObject obj)
        {
            if (obj["allOf"] is JsonArray { Count: 1 } all && obj["properties"] is null) { schema = all[0]; continue; }
            if (obj["allOf"] is JsonArray parts && parts.All(p => p?["properties"] is not null)) { schema = Merged(parts, obj["required"]); continue; }
            if ((obj["anyOf"] ?? obj["oneOf"]) is JsonArray union)
            {
                var others = union.Where(m => !IsNull(m)).ToList();
                nullable |= others.Count < union.Count;
                if (others.Count == 1) { schema = others[0]; continue; }
                break;
            }
            if (obj["type"] is JsonArray types && types.Any(t => t?.GetValue<string>() == "null")) nullable = true;
            if (obj["enum"] is JsonArray values && values.Any(v => v is null)) nullable = true;
            break;
        }
        return (schema, nullable);
    }

    /// <summary>An allOf of objects (a form's fields, one object each) read as the one object it describes.</summary>
    private static JsonObject Merged(JsonArray parts, JsonNode? outerRequired)
    {
        var properties = new JsonObject();
        var required = new JsonArray([.. (outerRequired?.AsArray() ?? []).Select(n => n?.DeepClone())]);
        foreach (var part in parts)
        {
            foreach (var (name, value) in part!["properties"]!.AsObject()) properties[name] = value?.DeepClone();
            foreach (var name in part["required"]?.AsArray() ?? []) required.Add(name?.DeepClone());
        }
        return new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = required };
    }

    private static bool IsAny(JsonNode? schema, JsonObject doc) =>
        (RefName(schema) is { } name ? Resolve(doc, name) : schema) is JsonObject obj
        && !obj.Any(p => p.Key is "type" or "properties" or "additionalProperties" or "items" or "enum" or "const" or "anyOf" or "oneOf" or "allOf" or "$ref");

    private static bool IsNull(JsonNode? schema) => schema?["type"] is JsonValue type && type.GetValue<string>() == "null";

    private static bool Bool(JsonNode? node) => node is JsonValue value && value.GetValue<bool>();

    private static string? RefName(JsonNode? schema) => schema?["$ref"]?.GetValue<string>().Split('/')[^1];

    private static JsonNode? Resolve(JsonObject doc, string name) => doc["components"]?["schemas"]?[name];

    private static List<JsonNode?>? Members(JsonNode? schema) =>
        (schema?["anyOf"] ?? schema?["oneOf"]) is JsonArray union ? [.. union.Where(m => !IsNull(m))] : null;

    /// <summary>A union by its members' names (or types), in order of name, read as a list of types reads.</summary>
    private static string Describe(List<JsonNode?>? members, JsonNode? schema) =>
        members is null ? TypeOf(schema) : string.Join(" or ", members.Select(m => RefName(m) ?? TypeOf(m)).Order(StringComparer.Ordinal));

    private static string? Enum(JsonNode? schema)
    {
        var values = schema?["enum"] is JsonArray list ? list.Where(v => v is not null).Select(v => v!.ToJsonString()).ToList()
            : schema?["const"] is { } one ? [one.ToJsonString()]
            : null;
        return values is null ? null : "[" + string.Join(", ", values.Order(StringComparer.Ordinal)) + "]";
    }

    /// <summary>The schema of a map's values; additionalProperties true reads as any value.</summary>
    private static JsonObject? MapValues(JsonNode? schema) => schema?["additionalProperties"] switch
    {
        JsonObject values => values,
        JsonValue allowed when allowed.GetValue<bool>() => [],
        _ => null,
    };

    /// <summary>A field with a default is always there to read; the generated types make it required too.</summary>
    private static bool HasDefault(JsonNode? schema) => schema is JsonObject obj && obj.ContainsKey("default");

    private static HashSet<string> Required(JsonNode? schema) =>
        [.. (schema?["required"]?.AsArray() ?? []).Select(r => r!.GetValue<string>())];

    private static string TypeOf(JsonNode? schema) => schema?["type"] switch
    {
        JsonValue type => type.GetValue<string>(),
        JsonArray types => string.Join(" or ", types.Select(t => t!.GetValue<string>()).Where(t => t != "null").Order(StringComparer.Ordinal)),
        _ when schema?["properties"] is not null || schema?["additionalProperties"] is not null => "object",
        _ when schema?["enum"] is not null || schema?["const"] is not null => "string",
        _ => "any",
    };
}
