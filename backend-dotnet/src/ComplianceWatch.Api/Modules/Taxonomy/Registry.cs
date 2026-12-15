namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>
/// A column holding a value of a list. `UniqueWith` names the other columns of a unique
/// constraint it sits in: a row whose twin already holds the merge target is dropped, not moved.
/// `Removable` rows are stamped removed (removed_at) instead of deleted, and only live ones
/// count. `DropTwins` false refuses a merge that would make twins. `Versioned` rows step their
/// version when re-pointed, so a stale If-Match cannot write the old value back.
/// </summary>
internal sealed record Link(string Table, string Column, string[] UniqueWith, bool Removable = false, bool DropTwins = true, bool Versioned = false);

/// <summary>An extra column of a list, exposed in `extra` under its camelCase name.</summary>
internal enum ExtraType { Bool, PositiveInt, NullablePositiveInt, Email, JurisdictionRef, Department }

internal sealed record Extra(string Column, string Name, ExtraType Type);

/// <summary>
/// One vocabulary list the generic routes serve (VOC-01, AC-VOC1): its table (its labels sit
/// in `{table}_label`), tier, kinds, extra columns and the links its usage count and merge
/// read. Tier 2 lists are the shared library's and change only through proposals (VOC-07);
/// tier 3 lists are the organisation's own, managed with `vocab.manage`.
/// </summary>
internal sealed record VocabList(
    string Name, int Tier, string? KindName = null, string[]? Kinds = null, bool KindRequired = false,
    Extra[]? Extras = null, bool FixedKeys = false, Link[]? Links = null, string? UsageSql = null, bool TeamOpenWork = false)
{
    public string Table => Name;
    public bool IsLibrary => Tier == Registry.LibraryTier;
    public IReadOnlyList<string> KindValues => Kinds ?? [];
    public IReadOnlyList<Extra> ExtraColumns => Extras ?? [];
    public IReadOnlyList<Link> LinkList => Links ?? [];

    /// <summary>The SQL counting the records that carry row `v`: the links' rows, or the list's own rule.</summary>
    public string Usage => UsageSql ?? (LinkList.Count == 0
        ? "0"
        : string.Join(" + ", LinkList.Select(l => $"(SELECT count(*) FROM {l.Table} u WHERE u.{l.Column} = v.id{(l.Removable ? " AND u.removed_at IS NULL" : "")})")));
}

internal static class Registry
{
    public const int LibraryTier = 2;
    public const int TenantTier = 3;

    private static readonly string[] PillTones = ["information", "notice", "positive", "warning", "negative", "brand"];

    private static Link L(string table, string column, params string[] uniqueWith) => new(table, column, uniqueWith);
    private static Link V(string table, string column) => new(table, column, [], Versioned: true);

    // Every row a team is named on (TEN-03, COL-04).
    private static readonly Link[] TeamLinks =
    [
        V("tenant_obligation", "owner_team_id"),
        V("tenant_obligation_scope", "owner_team_id"),
        V("gap", "owner_team_id"),
        V("licence", "owner_team_id"),
        L("internal_item", "owner_team_id"),
        L("team_member", "team_id", "user_id"),
        new("participant", "team_id", ["tenant_obligation_id", "case_id", "user_id"], Removable: true),
    ];

    public static readonly IReadOnlyList<VocabList> Lists =
    [
        // --- tier 2: library lists, curated through proposals (VOC-07) ---
        new("term_dimension", LibraryTier, "term_dimension_kind", ["scope", "classification", "opt_in"], true,
            [new("restricts_footprint", "restrictsFootprint", ExtraType.Bool)],
            UsageSql: "(SELECT count(*) FROM taxonomy_term u WHERE u.dimension_id = v.id)"),
        new("instrument_level", LibraryTier, "instrument_level_kind", ["standard"], false,
            [new("binding_default", "bindingDefault", ExtraType.Bool), new("rank", "rank", ExtraType.PositiveInt)],
            Links: [L("instrument", "level_id")]),
        new("provision_kind", LibraryTier, "provision_structural_kind", ["division", "unit", "annex"], true,
            [new("jurisdiction_id", "jurisdiction", ExtraType.JurisdictionRef)], Links: [L("provision", "kind_id")]),
        new("change_type", LibraryTier, "change_lifecycle_kind", ["pre_adoption", "adopted", "in_force", "supervisory", "recurring"], true,
            Links: [L("regulatory_change", "change_type_id")]),
        new("duty_type", LibraryTier, Links: [L("obligation", "duty_type_id")]),
        new("relation_type", LibraryTier, Links: [L("instrument_relation", "relation_type_id", "from_instrument_id", "to_instrument_id"), L("obligation_relation", "relation_type_id")]),
        new("source_kind", LibraryTier, Links: [L("source", "kind_id")]),
        new("urgency", LibraryTier, "pill_tone", PillTones, true,
            [new("ordinal", "ordinal", ExtraType.PositiveInt), new("sla_days", "slaDays", ExtraType.NullablePositiveInt)],
            Links: [L("regulatory_change", "suggested_urgency_id")]),
        new("library_tag", LibraryTier, Links: [L("obligation_tag", "tag_id", "obligation_id")]),
        new("flag", LibraryTier, Links: [L("change_term", "flag_id", "change_id")]),
        new("rejection_reason", LibraryTier),
        // The seed owns each jurisdiction's key (D-94): relabelled, retired or restored, never added or merged.
        new("jurisdiction", LibraryTier, "jurisdiction_kind", ["supranational", "country", "international"], true, FixedKeys: true,
            UsageSql: "(SELECT count(*) FROM instrument u WHERE u.jurisdiction_id = v.id) + (SELECT count(*) FROM authority u WHERE u.jurisdiction_id = v.id)"),
        // --- tier 3: the organisation's own lists, managed with vocab.manage ---
        new("tenant_tag", TenantTier, Links: [L("tagging", "tag_id", "subject_type", "subject_id")]),
        new("link_kind", TenantTier, Links: [new("internal_item", "kind_id", ["name"], DropTwins: false)]),
        new("effort_size", TenantTier),
        new("compliance_status", TenantTier, "compliance_category", ["compliant", "partly", "gap", "not_assessed"], true,
            [new("ordinal", "ordinal", ExtraType.PositiveInt)],
            Links: [V("tenant_obligation", "compliance_status_id"), V("tenant_obligation_scope", "compliance_status_id")]),
        new("risk_rating", TenantTier, "risk_level", ["low", "medium", "high"], true,
            [new("ordinal", "ordinal", ExtraType.PositiveInt)],
            Links: [V("tenant_obligation", "risk_rating_id"), V("tenant_obligation_scope", "risk_rating_id"), V("gap", "severity_id")]),
        new("case_sub_status", TenantTier, "case_status", ["new", "assigned", "assessing", "implementing", "signoff", "closed", "dismissed"], true),
        new("dismissal_reason", TenantTier),
        new("close_reason", TenantTier, "close_reason", ["signed_off", "not_applicable", "no_action"], true),
        new("gap_status", TenantTier, "gap_category", ["open", "remediating", "risk_accepted", "closed"], true, Links: [V("gap", "status_id")]),
        new("gap_source", TenantTier, Links: [V("gap", "source_id")]),
        new("risk_acceptance_reason", TenantTier, Links: [V("gap", "acceptance_reason_id")]),
        // A team that owns open work is not retired: its work moves first (TEN-03).
        new("team", TenantTier, Extras: [new("email", "email", ExtraType.Email), new("org_unit_id", "orgUnitId", ExtraType.Department)],
            Links: TeamLinks, TeamOpenWork: true),
        // The SEB edition's feedback lists (FBK-01, docs/seb/SPEC.md section 9).
        new("feedback_category", TenantTier, Links: [V("feedback", "category_id")]),
        new("feedback_status", TenantTier, "feedback_status_kind", ["open", "closed"], true, Links: [V("feedback", "status_id")]),
    ];

    private static readonly Dictionary<string, VocabList> ByName = Lists.ToDictionary(l => l.Name);

    public static VocabList? Find(string name) => ByName.GetValueOrDefault(name);
}
