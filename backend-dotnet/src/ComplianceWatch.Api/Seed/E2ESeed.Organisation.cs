namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    private sealed record Unit(string Name, string Kind, string? Parent = null, string OrgNumber = "", string? EntityTerm = null, string? Head = null);

    private sealed record LicenceSpec(string Unit, string Type, string ScopeNote, string[] Services, string Issuer = "", string? Owner = null, int? AuditInDays = null, int? ValidInDays = null);

    private sealed record Product(string Name, string Unit, string Status, string Owner, string[] Terms);

    private sealed record TeamSpec(string Key, string En, string Sv, string Unit, string[] Members);

    /// <summary>The department its head sees and its team (HOM-S9, HOM-S13, TEN-S8).</summary>
    internal const string RetailDepartment = "Retail Banking";
    internal const string RetailTeam = "retail_compliance";

    // The prototype's group (design/prototype/index.html), as e2e_seed.py's EXPECTED_ORG_REGISTER has it.
    private static readonly Unit[] Units =
    [
        new("Example Group", "group"),
        new("Example Bank AB", "legal_entity", "Example Group", "556000-0001", "legal_entity:bank"),
        new("Example Liv Försäkring AB", "legal_entity", "Example Group", "516000-0002", "legal_entity:insurer"),
        new("Example Fonder AB", "legal_entity", "Example Group", "556000-0003", "legal_entity:fund_company"),
        new(RetailDepartment, "business_area", "Example Bank AB", Head: "departmentHead"),
        new("Cards and payments", "business_unit", RetailDepartment, Head: "ownerApprover"),
        new("Risk control", "function", "Example Group", Head: "complianceOfficer"),
    ];

    private static readonly LicenceSpec[] Licences =
    [
        new("Example Bank AB", "legal_entity:bank", "Banking business", ["service_type:custody"]),
        new("Example Bank AB", "legal_entity:investment_firm", "Securities business, LVM 2 kap.", ["service_type:advice", "service_type:non_advised", "service_type:execution_only", "service_type:portfolio_management"]),
        new("Example Liv Försäkring AB", "legal_entity:insurer", "Life insurance business", []),
        new("Example Liv Försäkring AB", "legal_entity:insurer", "Insurance distribution", ["service_type:insurance_distribution"]),
        new("Example Fonder AB", "legal_entity:fund_company", "Fund operations, LVF", ["service_type:portfolio_management"]),
        // HOM-S15, AC-TEN1: the certificate whose next audit and expiry are deadlines on the roadmap.
        new("Example Bank AB", "standard:iso_iec_27001", "Information security management, ISO/IEC 27001:2022 certificate", [],
            "Example Certification AB", "complianceOfficer", 163, 790),
    ];

    private static readonly Product[] Products =
    [
        new("Self-directed trading", "Example Bank AB", "live", "owner", ["account_type:isk", "account_type:af", "account_type:depa", "service_type:non_advised", "service_type:execution_only", "service_type:custody"]),
        new("Guided investing", "Example Bank AB", "planned", "owner", ["account_type:isk", "service_type:advice", "service_type:portfolio_management"]),
        new("Kapitalförsäkring", "Example Liv Försäkring AB", "live", "owner", ["account_type:kf", "service_type:insurance_distribution", "service_type:advice"]),
        new("Pension insurance", "Example Liv Försäkring AB", "live", "complianceOfficer", ["account_type:pension", "service_type:insurance_distribution", "service_type:advice"]),
    ];

    private static readonly TeamSpec[] Teams =
    [
        new(RetailTeam, "Retail compliance", "Compliance privatmarknad", RetailDepartment, ["owner", "contributor", "svMember", "complianceOfficer"]),
        new("cards", "Cards", "Kort", "Cards and payments", ["ownerApprover", "admin", "contributor"]),
        new("legal", "Legal", "Juridik", "Risk control", ["reader", "approver"]),
    ];

    /// <summary>Units, licences, products and teams (TEN-01, TEN-02, TEN-04, TEN-05).</summary>
    private static async Task<int> SeedOrganisation(Context seed)
    {
        var terms = await Terms(seed);
        var rows = 0;
        foreach (var unit in Units)
        {
            var id = SeedSql.Id("org_unit", unit.Name);
            await seed.Seeded("org_unit", id, unit.Name, new
            {
                id,
                kind = unit.Kind,
                name = unit.Name,
                org_number = unit.OrgNumber,
                lei = "",
                country_code = "SE",
                active = true,
                version = 1,
                parent_id = unit.Parent is null ? (Guid?)null : SeedSql.Id("org_unit", unit.Parent),
                entity_term_id = unit.EntityTerm is null ? (Guid?)null : terms[unit.EntityTerm],
                head_user_id = unit.Head is null ? (Guid?)null : seed.Person(unit.Head),
            }, new { unit.Kind, parentId = unit.Parent is null ? (Guid?)null : SeedSql.Id("org_unit", unit.Parent) });
            rows++;
        }

        var fi = await seed.Sql.Scalar<Guid>("SELECT id FROM authority WHERE key = 'fi'");
        foreach (var licence in Licences)
        {
            var id = SeedSql.Id("licence", licence.ScopeNote);
            await seed.Seeded("licence", id, licence.ScopeNote, new
            {
                id,
                reference = "",
                scope_note = licence.ScopeNote,
                issuer = licence.Issuer,
                number = "",
                scope_statement = "",
                valid_until = licence.ValidInDays is null ? (DateOnly?)null : seed.Day(licence.ValidInDays.Value),
                next_audit_on = licence.AuditInDays is null ? (DateOnly?)null : seed.Day(licence.AuditInDays.Value),
                version = 1,
                org_unit_id = SeedSql.Id("org_unit", licence.Unit),
                authority_id = fi,
                licence_type_id = terms[licence.Type],
                owner_user_id = licence.Owner is null ? (Guid?)null : seed.Person(licence.Owner),
            }, new { orgUnitId = SeedSql.Id("org_unit", licence.Unit), licenceType = licence.Type, services = licence.Services });
            foreach (var service in licence.Services)
                await seed.Sql.Insert("licence_service_term", new { id = SeedSql.Id("licence_service_term", $"{licence.ScopeNote}:{service}"), licence_id = id, term_id = terms[service] });
            rows++;
        }

        foreach (var product in Products)
        {
            var id = SeedSql.Id("tenant_product", product.Name);
            await seed.Seeded("tenant_product", id, product.Name, new
            {
                id,
                name = product.Name,
                description = "",
                status = product.Status,
                version = 1,
                org_unit_id = SeedSql.Id("org_unit", product.Unit),
                owner_user_id = seed.Person(product.Owner),
            }, new { product.Status, terms = product.Terms });
            foreach (var term in product.Terms)
                await seed.Sql.Insert("tenant_product_term", new { id = SeedSql.Id("tenant_product_term", $"{product.Name}:{term}"), product_id = id, term_id = terms[term] });
            rows++;
        }

        var sortOrder = await seed.Sql.Scalar<int>("SELECT coalesce(max(sort_order), 0) FROM team");
        foreach (var team in Teams)
        {
            var id = SeedSql.Id("team", team.Key);
            await seed.Seeded("team", id, $"team:{team.Key}", new
            {
                id,
                key = team.Key,
                kind = (string?)null,
                usage_note = "",
                sort_order = ++sortOrder,
                active = true,
                is_system = false,
                is_default = false,
                created = seed.At(-200),
                version = 1,
                email = "",
                org_unit_id = SeedSql.Id("org_unit", team.Unit),
            }, new { orgUnitId = SeedSql.Id("org_unit", team.Unit) });
            await seed.Sql.Insert("team_label", new { id = SeedSql.Id("team_label", $"{team.Key}:en"), language = "en", text = team.En, is_original = true, is_machine = false, vocabulary_id = id });
            await seed.Sql.Insert("team_label", new { id = SeedSql.Id("team_label", $"{team.Key}:sv"), language = "sv", text = team.Sv, is_original = false, is_machine = false, vocabulary_id = id });
            foreach (var member in team.Members)
                await seed.Sql.Insert("team_member", new { id = SeedSql.Id("team_member", $"{team.Key}:{member}"), team_id = id, user_id = seed.Person(member) });
            rows++;
        }
        return rows;
    }
}
