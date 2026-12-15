using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ComplianceWatch.Platform.Http;

namespace ComplianceWatch.Modules.Proposals;

// One named payload per kind (PRO-01), camelCase on the wire. A field the kind does not name is
// refused (NFR-S10), so a tone or a colour never rides along; the stored payload is the parsed
// one, cleaned, with null fields left out (Django's model_dump(exclude_none=True)).

internal abstract partial class Payload
{
    /// <summary>The fields whose shape the schema refuses: lengths, patterns and list caps.</summary>
    public virtual IEnumerable<string> BadFields(ProposalsSettings s) => [];

    /// <summary>The fields that need a source, named as the console names them (`sourced_fields`).</summary>
    public virtual List<string> SourcedFields() => [];

    /// <summary>A new record's or a recurring duty's sourced fields are exactly what `fieldSources` may name; a vocabulary payload's are its own fields.</summary>
    public virtual List<string> SourceableFields() => [.. Json().Select(p => p.Key).Order(StringComparer.Ordinal)];

    public JsonObject Json() => JsonSerializer.SerializeToNode(this, GetType(), PayloadJson.Options)!.AsObject();

    protected static bool Over(string? value, int max) => value is not null && value.Length > max;
    protected static bool Between(string? value, int min, int max) => value is not null && (value.Length < min || value.Length > max);
    protected static IEnumerable<string> Sorted(string name, IReadOnlyDictionary<string, string>? texts) =>
        (texts ?? new Dictionary<string, string>()).Keys.Order(StringComparer.Ordinal).Select(language => $"{name}.{language}");

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    public static partial Regex StableKey();

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*(?:/[a-z0-9]+(?:-[a-z0-9]+)*)?$")]
    public static partial Regex ProvisionKey();

    [GeneratedRegex(@"^[a-z0-9-]+$")]
    public static partial Regex LanguageKey();

    protected static bool BadStableKey(string? key, int max = 120) => key is not null && (key.Length > max || !StableKey().IsMatch(key));
}

/// <summary>A payload that names a list or a dimension and a row by key with labels.</summary>
internal interface INamedPayload
{
    string Key { get; }
    Dictionary<string, string> Labels { get; set; }
}

internal sealed class VocabularyCreatePayload : Payload, INamedPayload
{
    public required string List { get; set; }
    public required string Key { get; set; }
    public required Dictionary<string, string> Labels { get; set; }
    public string UsageNote { get; set; } = "";
    public string? Kind { get; set; }
    public int? SortOrder { get; set; }
    public Dictionary<string, JsonNode?> Extra { get; set; } = [];
}

internal sealed class VocabularyRelabelPayload : Payload, INamedPayload
{
    public required string List { get; set; }
    public required string Key { get; set; }
    public Dictionary<string, string> Labels { get; set; } = [];
    public string? UsageNote { get; set; }
    public int? SortOrder { get; set; }
    public Dictionary<string, JsonNode?>? Extra { get; set; }
}

internal sealed class VocabularyRetirePayload : Payload
{
    public required string List { get; set; }
    public required string Key { get; set; }
}

internal sealed class VocabularyMergePayload : Payload
{
    public required string List { get; set; }
    public required string Key { get; set; }
    public required string Into { get; set; }
}

internal sealed class TermCreatePayload : Payload, INamedPayload
{
    public required string Dimension { get; set; }
    public required string Key { get; set; }
    public required Dictionary<string, string> Labels { get; set; }
    public string UsageNote { get; set; } = "";
    public string? Parent { get; set; }
}

internal sealed class TermUpdatePayload : Payload, INamedPayload
{
    public required string Dimension { get; set; }
    public required string Key { get; set; }
    public Dictionary<string, string> Labels { get; set; } = [];
    public string? UsageNote { get; set; }
    public int? SortOrder { get; set; }
}

internal sealed class ObligationVersionPayload : Payload
{
    public required Dictionary<string, string> Summaries { get; set; }
    public required string OriginalLanguage { get; set; }
    public bool IsMachine { get; set; }
    public DateOnly? EffectiveFrom { get; set; }
    public string EffectiveFromPrecision { get; set; } = "day";
    public List<string>? Terms { get; set; }
    public Dictionary<string, string>? Titles { get; set; }
    public string? RefLabel { get; set; }
    public List<string>? Provisions { get; set; }

    public override IEnumerable<string> BadFields(ProposalsSettings s)
    {
        if (Terms?.Count > s.ScopeMaxTerms) yield return "terms";
        if (Between(RefLabel, 1, 200)) yield return "refLabel";
        if (Provisions?.Count > s.ObligationMaxProvisions || Provisions?.Any(p => p.Length > 200 || !ProvisionKey().IsMatch(p)) == true) yield return "provisions";
    }

    public override List<string> SourcedFields()
    {
        var fields = Sorted("summaries", Summaries).ToList();
        if (EffectiveFrom is not null) fields.Add("effectiveFrom");
        if (Terms is not null) fields.Add("terms");
        fields.AddRange(Sorted("titles", Titles));
        if (RefLabel is not null) fields.Add("refLabel");
        if (Provisions is not null) fields.Add("provisions");
        return fields;
    }

    public override List<string> SourceableFields() => SourcedFields();
}

internal sealed class InstrumentPayload : Payload
{
    public required string Key { get; set; }
    public required Dictionary<string, string> Titles { get; set; }
    public required string OriginalLanguage { get; set; }
    public bool IsMachine { get; set; }
    public required string ShortName { get; set; }
    public required string OfficialRef { get; set; }
    public string EliUri { get; set; } = "";
    public required string Level { get; set; }
    public bool? Binding { get; set; }
    public required string Jurisdiction { get; set; }
    public string? Authority { get; set; }
    public required string Regime { get; set; }
    public DateOnly? InForceFrom { get; set; }
    public string InForceFromPrecision { get; set; } = "day";
    public DateOnly? InForceTo { get; set; }
    public string InForceToPrecision { get; set; } = "day";
    public string ImplementsNote { get; set; } = "";

    public override IEnumerable<string> BadFields(ProposalsSettings s)
    {
        if (BadStableKey(Key)) yield return "key";
        if (Between(ShortName, 1, 120)) yield return "shortName";
        if (Between(OfficialRef, 1, 200)) yield return "officialRef";
        if (Over(EliUri, 2000)) yield return "eliUri";
    }

    public override List<string> SourcedFields()
    {
        var fields = Sorted("titles", Titles).ToList();
        fields.AddRange(["shortName", "officialRef"]);
        if (EliUri.Length > 0) fields.Add("eliUri");
        fields.Add("level");
        if (Binding is not null) fields.Add("binding");
        fields.Add("jurisdiction");
        if (Authority is not null) fields.Add("authority");
        fields.Add("regime");
        if (InForceFrom is not null) fields.Add("inForceFrom");
        if (InForceTo is not null) fields.Add("inForceTo");
        if (ImplementsNote.Length > 0) fields.Add("implementsNote");
        return fields;
    }

    public override List<string> SourceableFields() => SourcedFields();
}

internal sealed class InstrumentSummaryPayload : Payload
{
    public required string Instrument { get; set; }
    public required Dictionary<string, string> Summaries { get; set; }
    public required string OriginalLanguage { get; set; }
    public bool IsMachine { get; set; }

    public override IEnumerable<string> BadFields(ProposalsSettings s)
    {
        if (BadStableKey(Instrument)) yield return "instrument";
    }

    public override List<string> SourcedFields() => ["instrument", .. Sorted("summaries", Summaries)];

    public override List<string> SourceableFields() => SourcedFields();
}

internal sealed class TranslationsPayload : Payload
{
    public required string Target { get; set; }
    public required string Key { get; set; }
    public int? Version { get; set; }
    public Dictionary<string, string> Titles { get; set; } = [];
    public string TitlesFrom { get; set; } = "";
    public Dictionary<string, string> Summaries { get; set; } = [];
    public string SummariesFrom { get; set; } = "";

    public override IEnumerable<string> BadFields(ProposalsSettings s)
    {
        if (BadStableKey(Key)) yield return "key";
        if (Version < 1) yield return "version";
    }

    public override List<string> SourcedFields() => [.. Sorted("titles", Titles), .. Sorted("summaries", Summaries)];

    public override List<string> SourceableFields() => SourcedFields();
}

internal sealed class ObligationPayload : Payload
{
    public required string Key { get; set; }
    public required string Instrument { get; set; }
    public required Dictionary<string, string> Titles { get; set; }
    public required Dictionary<string, string> Summaries { get; set; }
    public required string OriginalLanguage { get; set; }
    public bool IsMachine { get; set; }
    public required string RefLabel { get; set; }
    public required string DutyType { get; set; }
    public DateOnly? EffectiveFrom { get; set; }
    public string EffectiveFromPrecision { get; set; } = "day";
    public List<string>? Terms { get; set; }

    public override IEnumerable<string> BadFields(ProposalsSettings s)
    {
        if (BadStableKey(Key)) yield return "key";
        if (Between(RefLabel, 1, 200)) yield return "refLabel";
        if (Terms?.Count > s.ScopeMaxTerms) yield return "terms";
    }

    public override List<string> SourcedFields()
    {
        var fields = new List<string> { "instrument" };
        fields.AddRange(Sorted("titles", Titles));
        fields.AddRange(Sorted("summaries", Summaries));
        fields.AddRange(["refLabel", "dutyType"]);
        if (EffectiveFrom is not null) fields.Add("effectiveFrom");
        if (Terms is not null) fields.Add("terms");
        return fields;
    }

    public override List<string> SourceableFields() => SourcedFields();
}

/// <summary>A provision's text, new or versioned (INV-02, INV-05).</summary>
internal interface ILawText
{
    Dictionary<string, string> Texts { get; set; }
    string OriginalLanguage { get; }
    bool IsMachine { get; }
    List<string>? OfficialLanguages { get; set; }
    List<string>? Obligations { get; set; }
    DateOnly? EffectiveFrom { get; }
    string EffectiveFromPrecision { get; }
}

internal sealed class ProvisionPayload : Payload, ILawText
{
    public required string Key { get; set; }
    public required string Instrument { get; set; }
    public string? Parent { get; set; }
    public required string ProvisionKind { get; set; }
    public required string RefLabel { get; set; }
    public string Heading { get; set; } = "";
    public int SortOrder { get; set; }
    public required Dictionary<string, string> Texts { get; set; }
    public required string OriginalLanguage { get; set; }
    public bool IsMachine { get; set; }
    public List<string>? OfficialLanguages { get; set; }
    public List<string>? Obligations { get; set; }
    public DateOnly? EffectiveFrom { get; set; }
    public string EffectiveFromPrecision { get; set; } = "day";

    public override IEnumerable<string> BadFields(ProposalsSettings s)
    {
        if (Key is not null && (Key.Length > 200 || !ProvisionKey().IsMatch(Key))) yield return "key";
        if (Between(RefLabel, 1, 200)) yield return "refLabel";
        if (OfficialLanguages?.Count > 9 || OfficialLanguages?.Any(l => l.Length > 8 || !LanguageKey().IsMatch(l)) == true) yield return "officialLanguages";
        if (Obligations?.Count > s.ProvisionMaxObligations || Obligations?.Any(o => BadStableKey(o)) == true) yield return "obligations";
    }

    public override List<string> SourcedFields()
    {
        var fields = new List<string> { "instrument" };
        if (Parent is not null) fields.Add("parent");
        fields.AddRange(["provisionKind", "refLabel"]);
        if (Heading.Length > 0) fields.Add("heading");
        fields.AddRange(Sorted("texts", Texts));
        if (Obligations is not null) fields.Add("obligations");
        if (EffectiveFrom is not null) fields.Add("effectiveFrom");
        return fields;
    }

    public override List<string> SourceableFields() => SourcedFields();
}

internal sealed class ProvisionVersionPayload : Payload, ILawText
{
    public required Dictionary<string, string> Texts { get; set; }
    public required string OriginalLanguage { get; set; }
    public bool IsMachine { get; set; }
    public List<string>? OfficialLanguages { get; set; }
    public List<string>? Obligations { get; set; }
    public DateOnly? EffectiveFrom { get; set; }
    public string EffectiveFromPrecision { get; set; } = "day";

    public override IEnumerable<string> BadFields(ProposalsSettings s)
    {
        if (OfficialLanguages?.Count > 9 || OfficialLanguages?.Any(l => l.Length > 8 || !LanguageKey().IsMatch(l)) == true) yield return "officialLanguages";
        if (Obligations?.Count > s.ProvisionMaxObligations || Obligations?.Any(o => BadStableKey(o)) == true) yield return "obligations";
    }

    public override List<string> SourcedFields()
    {
        var fields = Sorted("texts", Texts).ToList();
        if (EffectiveFrom is not null) fields.Add("effectiveFrom");
        if (Obligations is not null) fields.Add("obligations");
        return fields;
    }

    public override List<string> SourceableFields() => SourcedFields();
}

internal sealed class RecurringDutyPayload : Payload
{
    public required string Title { get; set; }
    public required string RecurrenceRule { get; set; }
    public string DueRuleNote { get; set; } = "";
    public string? RecipientAuthority { get; set; }
    public int LeadDays { get; set; }

    public override IEnumerable<string> BadFields(ProposalsSettings s)
    {
        if (Between(Title, 1, 300)) yield return "title";
        if (Between(RecurrenceRule, 1, 500)) yield return "recurrenceRule";
        if (Over(DueRuleNote, s.TextMaxChars)) yield return "dueRuleNote";
        if (LeadDays is < 0 or > 366) yield return "leadDays";
    }

    public override List<string> SourcedFields()
    {
        var fields = new List<string> { "title", "recurrenceRule" };
        if (DueRuleNote.Length > 0) fields.Add("dueRuleNote");
        if (RecipientAuthority is not null) fields.Add("recipientAuthority");
        if (LeadDays != 0) fields.Add("leadDays");
        return fields;
    }

    public override List<string> SourceableFields() => SourcedFields();
}

internal sealed class ControlPayload : Payload
{
    public required string Obligation { get; set; }
    public required string Name { get; set; }
    public string Reference { get; set; } = "";

    public override IEnumerable<string> BadFields(ProposalsSettings s)
    {
        if (BadStableKey(Obligation)) yield return "obligation";
        if (Between(Name, 1, 200)) yield return "name";
        if (Over(Reference, 200)) yield return "reference";
    }

    // The obligation it serves is the organisation's own record, named by key: not a sourced fact.
    public override List<string> SourcedFields() => Reference.Length > 0 ? ["name", "reference"] : ["name"];

    public override List<string> SourceableFields() => SourcedFields();
}

internal static class PayloadJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        NumberHandling = JsonNumberHandling.Strict,
    };

    /// <summary>The payload as its kind's named schema, or 422 naming the fields to fix. Run when a
    /// proposal is made and again when it is applied.</summary>
    public static T Parse<T>(string json, ProposalsSettings settings) where T : Payload => (T)Parse(typeof(T), json, settings);

    public static Payload Parse(Type type, string json, ProposalsSettings settings)
    {
        if (json.Contains("\\u0000", StringComparison.Ordinal) || json.Contains('\0', StringComparison.Ordinal))
            throw Problems.Of("validation_error", "A text in the payload holds a NUL character, which no text may.");
        Payload? parsed;
        try
        {
            parsed = (Payload?)JsonSerializer.Deserialize(json, type, Options);
        }
        catch (JsonException e)
        {
            var field = string.IsNullOrEmpty(e.Path) || e.Path == "$" ? "payload" : e.Path.TrimStart('$', '.');
            throw Problems.Of("validation_error", $"Fix these payload fields: {field}.");
        }
        if (parsed is null) throw Problems.Of("validation_error", "Fix these payload fields: payload.");
        var bad = parsed.BadFields(settings).ToList();
        if (bad.Count > 0) throw Problems.Of("validation_error", $"Fix these payload fields: {string.Join(", ", bad)}.");
        return parsed;
    }

    public static string Serialize(Payload payload) => JsonSerializer.Serialize(payload, payload.GetType(), Options);
}

/// <summary>What one proposal kind is (PRO-01). Every flag defaults to off, so a kind added later
/// names no target, is not the organisation's own and waits for a person.</summary>
internal sealed record KindRule(
    Type Payload,
    string Family = "",
    string? Target = null,
    bool Version = false,
    bool NewRecord = false,
    bool Named = false,
    bool Private = false,
    bool PrivateOnly = false,
    bool AgentConfirmable = false);

/// <summary>The one table of proposal kinds; every set below is derived from it. A provision and its
/// versions, an instrument's summary (D-124) and machine translations (D-129) name no confirming
/// agent, so they wait for a person.</summary>
internal static class Kinds
{
    public const string VocabularyCreate = "vocabulary_create";
    public const string VocabularyRelabel = "vocabulary_relabel";
    public const string VocabularyRetire = "vocabulary_retire";
    public const string VocabularyMerge = "vocabulary_merge";
    public const string VocabularyRestore = "vocabulary_restore";
    public const string TermCreate = "term_create";
    public const string TermUpdate = "term_update";
    public const string NewObligationVersion = "new_obligation_version";
    public const string NewInstrument = "new_instrument";
    public const string NewObligation = "new_obligation";
    public const string NewProvision = "new_provision";
    public const string NewProvisionVersion = "new_provision_version";
    public const string ObligationScope = "obligation_scope";
    public const string NewRecurringDuty = "new_recurring_duty";
    public const string NewControl = "new_control";
    public const string NewInstrumentSummary = "new_instrument_summary";
    public const string NewTranslations = "new_translations";

    public const string ObligationTarget = "obligation";
    public const string ProvisionTarget = "provision";

    public static readonly IReadOnlyDictionary<string, KindRule> All = new Dictionary<string, KindRule>
    {
        [VocabularyCreate] = new(typeof(VocabularyCreatePayload), "vocabulary", Named: true, AgentConfirmable: true),
        [VocabularyRelabel] = new(typeof(VocabularyRelabelPayload), "vocabulary", Named: true, AgentConfirmable: true),
        [VocabularyRetire] = new(typeof(VocabularyRetirePayload), "vocabulary", AgentConfirmable: true),
        [VocabularyRestore] = new(typeof(VocabularyRetirePayload), "vocabulary", AgentConfirmable: true),
        [VocabularyMerge] = new(typeof(VocabularyMergePayload), "vocabulary", AgentConfirmable: true),
        [TermCreate] = new(typeof(TermCreatePayload), "term", Named: true, AgentConfirmable: true),
        [TermUpdate] = new(typeof(TermUpdatePayload), "term", Named: true, AgentConfirmable: true),
        [NewObligationVersion] = new(typeof(ObligationVersionPayload), "obligation", ObligationTarget, Version: true, AgentConfirmable: true),
        [NewInstrument] = new(typeof(InstrumentPayload), NewRecord: true, Private: true, AgentConfirmable: true),
        [NewObligation] = new(typeof(ObligationPayload), NewRecord: true, Private: true, AgentConfirmable: true),
        [NewProvision] = new(typeof(ProvisionPayload), NewRecord: true),
        [NewProvisionVersion] = new(typeof(ProvisionVersionPayload), Target: ProvisionTarget, Version: true),
        [NewRecurringDuty] = new(typeof(RecurringDutyPayload), Target: ObligationTarget, AgentConfirmable: true),
        [NewControl] = new(typeof(ControlPayload), Private: true, PrivateOnly: true),
        [NewInstrumentSummary] = new(typeof(InstrumentSummaryPayload), NewRecord: true),
        [NewTranslations] = new(typeof(TranslationsPayload), NewRecord: true),
    };

    /// <summary>Every kind in the order Django's ProposalKind lists them, for the refusal that names them.</summary>
    public static readonly IReadOnlyList<string> Order =
    [
        VocabularyCreate, VocabularyRelabel, VocabularyRetire, VocabularyMerge, VocabularyRestore, TermCreate, TermUpdate,
        NewObligationVersion, NewInstrument, NewObligation, NewProvision, NewProvisionVersion, ObligationScope, NewRecurringDuty,
        NewControl, NewInstrumentSummary, NewTranslations,
    ];

    public static bool IsUntargeted(string kind) => All.TryGetValue(kind, out var rule) && (rule.NewRecord || rule.PrivateOnly);

    /// <summary>A reviewer checks a record kind's sourced facts against the same source (PRO-02).</summary>
    public static bool IsCorrectable(string kind) => All.TryGetValue(kind, out var rule) && (rule.Target is not null || rule.NewRecord);

    /// <summary>The payloads whose sources are https links only: a new record and a control.</summary>
    public static bool IsLinkSourced(Payload payload) =>
        payload is InstrumentPayload or ObligationPayload or ProvisionPayload or InstrumentSummaryPayload or TranslationsPayload or ControlPayload;
}
