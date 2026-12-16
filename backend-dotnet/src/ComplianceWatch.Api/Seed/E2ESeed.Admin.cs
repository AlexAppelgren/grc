namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    /// <summary>The custom role the admin journeys give and take (ID-S14, ADM-S2) and one administrator already holds.</summary>
    internal const string CustomRole = "sanctions_lead";

    /// <summary>
    /// What the administration journeys need beyond the roster: a custom role, which one
    /// administrator holds so that the refusal to change a role one holds oneself can be read
    /// (ID-09), and one event the worker gave up, for the console's system health (ADM-02).
    /// </summary>
    private static async Task<int> SeedAdmin(Context seed)
    {
        var role = SeedSql.Id("tenant_role", CustomRole);
        // It grants nothing an administrator lacks, so holding it changes no screen of theirs.
        string[] permissions = ["cases.read", "library.read"];
        var added = await seed.Seeded("tenant_role", role, CustomRole, new
        {
            id = role,
            key = CustomRole,
            kind = (string?)null,
            usage_note = "Leads the sanctions screening reviews.",
            sort_order = await seed.Sql.Scalar<int>("SELECT coalesce(max(sort_order), 0) + 1 FROM tenant_role"),
            active = true,
            is_system = false,
            is_default = false,
            created = seed.At(-120),
            permissions,
            entra_app_role = (string?)null,
        }, new { key = CustomRole, permissions });
        await seed.Sql.Insert("tenant_role_label", new { id = SeedSql.Id("tenant_role_label", $"{CustomRole}:en"), language = "en", text = "Sanctions lead", is_original = true, is_machine = false, vocabulary_id = role });
        await seed.Sql.Insert("tenant_role_label", new { id = SeedSql.Id("tenant_role_label", $"{CustomRole}:sv"), language = "sv", text = "Sanktionsansvarig", is_original = false, is_machine = false, vocabulary_id = role });
        await seed.Sql.Insert("membership_role", new
        {
            id = SeedSql.Id("membership_role", $"securityAdmin:{CustomRole}"),
            created_at = seed.At(-120),
            membership_id = SeedSql.Id("membership", "securityAdmin"),
            role_id = role,
        });

        // The event the role's seeding wrote stands in for one the worker gave up: no handler
        // reads its topic, so nothing was lost, and once a person hands it back the worker
        // delivers it at its next pass. Twenty is the most OUTBOX_MAX_ATTEMPTS can be set to,
        // so the event counts as given up whatever the run's setting. Only the delivery state
        // changes, which the table's guard allows.
        if (added)
            await seed.Sql.Execute(
                """
                UPDATE outbox_event SET attempts = 20, last_error = 'TimeoutException', next_attempt_at = NULL
                WHERE published_at IS NULL AND audit_event_id IN (SELECT id FROM audit_event WHERE subject_type = 'tenant_role' AND subject_id = @p1 AND action = 'tenant_role.seeded')
                """, role);
        return 1;
    }
}
