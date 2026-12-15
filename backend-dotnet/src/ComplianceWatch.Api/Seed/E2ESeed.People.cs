namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    /// <summary>
    /// The organisation's content languages and the roster's people. A seeded person holds in
    /// the app exactly the roles the identity provider gives them as app roles, so a sign-in
    /// changes nothing; a person the roster marks as not seeded exists only at the identity
    /// provider.
    /// </summary>
    private static async Task<int> SeedPeople(Context seed)
    {
        var languages = await seed.Sql.Map("SELECT key, id FROM language");
        var roles = await seed.Sql.Map("SELECT key, id FROM tenant_role");
        var platformRoles = await seed.Sql.Map("SELECT key, id FROM platform_role");

        // Swedish first, then English, as the prototype's bank publishes (TEN-03).
        string[] contentLanguages = ["sv", "en"];
        for (var i = 0; i < contentLanguages.Length; i++)
            await seed.Sql.Insert("content_language", new { id = SeedSql.Id("content_language", contentLanguages[i]), sort_order = i, language_id = languages[contentLanguages[i]] });
        await seed.Sql.Execute("UPDATE organisation SET default_language_id = @p1 WHERE default_language_id IS NULL", languages["sv"]);

        var people = 0;
        foreach (var (key, login) in seed.Roster.Logins.Where(l => l.Value.Seeded))
        {
            await seed.Seeded("app_user", login.Id, login.Name, new
            {
                id = login.Id,
                email = login.Email,
                name = login.Name,
                status = "active",
                created_at = seed.At(-200),
                last_seen_at = (DateTime?)null,
                deactivated_at = login.Deactivated ? seed.At(-3) : (DateTime?)null,
                locale_id = languages[login.Locale],
                entra_oid = login.Oid,
            }, new { key, deactivated = login.Deactivated });
            var membership = SeedSql.Id("membership", key);
            await seed.Sql.Insert("membership", new
            {
                id = membership,
                title = login.Title,
                notification_prefs = new Jsonb("{}"),
                deactivated_at = login.Deactivated ? seed.At(-3) : (DateTime?)null,
                created_at = seed.At(-200),
                user_id = login.Id,
            });
            foreach (var role in login.Roles)
                await seed.Sql.Insert("membership_role", new { id = SeedSql.Id("membership_role", $"{key}:{role}"), created_at = seed.At(-200), membership_id = membership, role_id = roles[role] });
            foreach (var role in login.PlatformRoles)
                await seed.Sql.Insert("platform_role_assignment", new { id = SeedSql.Id("platform_role_assignment", $"{key}:{role}"), created_at = seed.At(-200), role_id = platformRoles[role], user_id = login.Id });
            people++;
        }
        return people;
    }

    /// <summary>
    /// The regulatory scope (FP-01, J-6): the prototype bank's, operating in Sweden, less the
    /// pension account type, the one term an outside-scope journey needs left out (FP-S4).
    /// </summary>
    private static readonly string[] Footprint =
    [
        "regime:securities", "regime:insurance", "regime:tax", "regime:data_protection", "regime:aml", "regime:ai_ict", "regime:banking", "regime:payments",
        "account_type:isk", "account_type:af", "account_type:depa", "account_type:kf",
        "legal_entity:bank", "legal_entity:insurer", "legal_entity:fund_company",
        "service_type:advice", "service_type:non_advised", "service_type:execution_only", "service_type:portfolio_management", "service_type:custody", "service_type:insurance_distribution",
        "client_category:retail", "client_category:professional",
        "jurisdiction:se",
    ];

    /// <summary>Taxonomy terms by "dimension:key".</summary>
    internal static Task<Dictionary<string, Guid>> Terms(Context seed) =>
        seed.Sql.Map("SELECT d.key || ':' || t.key, t.id FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id");

    private static async Task<int> SeedFootprint(Context seed)
    {
        var terms = await Terms(seed);
        foreach (var term in Footprint)
        {
            var id = SeedSql.Id("footprint_term", term);
            await seed.Seeded("footprint_term", id, term,
                new { id, added_at = seed.At(-200), term_id = terms[term], added_by_id = seed.Person("admin") }, new { term });
        }
        return Footprint.Length;
    }
}
