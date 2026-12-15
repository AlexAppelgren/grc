using System.Security.Cryptography;
using System.Text;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;

namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    /// <summary>One action on a seeded case. An open one is due `DueInDays` from today (negative is overdue); a done one was due and done in the case's past.</summary>
    private sealed record CaseAction(string Title, string Owner, bool Done, int DueInDays = 0);

    /// <summary>
    /// The case one journey spends: its own change, the category it starts in and the people on
    /// it, each a key of the roster. `RequestedBy` asked for the sign-off; a closed case was
    /// signed off by the approver, a dismissed one dismissed by the compliance officer.
    /// </summary>
    private sealed record CaseJourney(
        string Key, string Title, string Status, string Urgency, string? Owner = null, string? RequestedBy = null, CaseAction[]? Actions = null, bool ThisWeek = false);

    /// <summary>A piece of evidence on a seeded case. A file carries its scan state; a link carries its address and reads clean.</summary>
    private sealed record CaseEvidencePiece(string Change, string Name, string ScanState = "clean", string Url = "");

    /// <summary>CAS-S14 (J-2): the change the compliance officer triages from this week's briefing.</summary>
    internal const string BriefedChange = "chg-e2e-case-j2";
    /// <summary>CAS-S10: the change whose sign-off must leave the obligation it links to untouched.</summary>
    internal const string SignoffChange = "chg-e2e-case-signoff";
    internal const string SignoffSpotCheckObligation = "obl-isk-control-statements";

    private static readonly CaseAction[] TwoDone =
    [
        new("Map current KYC data against AMLR requirements", "owner", Done: true),
        new("Brief the onboarding team", "contributor", Done: true),
    ];

    // e2e_seed.py's EXPECTED_CASE_JOURNEYS: one change and one case per journey that moves a
    // case, so journeys running side by side never share one. The order is part of the data:
    // each change was first seen a day before the one above it.
    private static readonly CaseJourney[] CaseJourneys =
    [
        new("chg-e2e-case-triage", "ESMA proposes shorter pre-settlement timeframes ahead of T+1", "new", "within_3_months"),
        new("chg-e2e-case-dismiss", "FI updates its guidance on complaints handling in investment services", "new", "monitor"),
        new("chg-e2e-case-assess", "Retail Investment Strategy moves towards publication", "assigned", "within_3_months", "owner"),
        new("chg-e2e-case-assigned", "FI amends the rules on reporting large exposures", "assigned", "six_months_plus", "owner"),
        new("chg-e2e-case-actions", "EU moves to T+1 settlement", "assessing", "within_3_months", "owner"),
        new("chg-e2e-case-actions-locked", "FI tightens the rules on inducements in portfolio management", "signoff", "within_3_months", "owner", "owner", TwoDone),
        new("chg-e2e-case-evidence", "AMLR applies directly across the EU", "implementing", "act_now", "owner",
            Actions:
            [
                new("Map current KYC data against AMLR requirements", "owner", Done: true),
                new("Brief the onboarding team", "contributor", Done: false, DueInDays: 40),
            ]),
        new("chg-e2e-case-signoff-guards", "Riksgälden fixes the government borrowing rate used for ISK and KF tax", "implementing", "act_now", "owner",
            Actions: [new("Update the ISK and KF tax rate in the statements", "owner", Done: false, DueInDays: -1)]),
        new("chg-e2e-case-self-signoff", "FI amends the rules on client categorisation", "signoff", "within_3_months", "ownerApprover", "ownerApprover",
            [
                new("Redesign the warning so it cannot be passed with one tap", "ownerApprover", Done: true),
                new("Log the client's choice", "contributor", Done: true),
            ]),
        new(SignoffChange, "ESMA updates its guidelines on product governance", "signoff", "within_3_months", "owner", "owner", TwoDone),
        new("chg-e2e-case-file", "FI adopts new rules on reporting best execution", "closed", "within_3_months", "owner", "owner",
            [
                new("Sample test 40 switch cases", "owner", Done: true),
                new("Brief the onboarding team", "contributor", Done: true),
            ]),
        new("chg-e2e-case-j3", "FI consults on sustainability preferences in the suitability assessment", "assigned", "within_3_months", "ownerApprover"),
        // The seventh category, so a list, a filter and a restore each find a dismissed case.
        new("chg-e2e-case-dismissed", "ESMA publishes questions and answers on crypto-asset white papers", "dismissed", "monitor"),
        // J-2 (CAS-S14): first seen this week, so it is in the running week's briefing, and dated
        // after the week's lead, so it never leads it; its "So what?" is still the library's draft.
        new(BriefedChange, "FI shortens the deadline for suspicious transaction reports", "new", "act_now", ThisWeek: true),
        // The collaboration journeys' cases (E2ESeed.Collab.cs): COL-S1 comments on the first;
        // COL-S9 and COL-S12 read the people and the comments the seed puts on the second.
        new(CommentChange, "FI amends the custody rules for client assets", "assigned", "within_3_months", "owner"),
        new(ParticipationChange, "FI clarifies the reporting of securities lending", "assessing", "six_months_plus", "ownerApprover"),
    ];

    private static readonly CaseEvidencePiece[] CaseEvidencePieces =
    [
        new("chg-e2e-case-evidence", "AMLR gap analysis.pdf"),
        new("chg-e2e-case-evidence", "Customer due diligence checklist.pdf", ScanState: "pending"),
        new("chg-e2e-case-evidence", "Vendor questionnaire.pdf", ScanState: "infected"),
        new("chg-e2e-case-actions-locked", "Inducements policy 2026.pdf"),
        new("chg-e2e-case-self-signoff", "Client categorisation procedure.pdf"),
        new(SignoffChange, "Product governance review.pdf"),
        new("chg-e2e-case-file", "Best execution report 2026.pdf"),
        new("chg-e2e-case-file", "FI decision memo", Url: "https://intranet.example-bank.test/memo/42"),
    ];

    // The path every worked case walks, and the day after its first sighting each move was made.
    private static readonly string[] CasePath = ["new", "assigned", "assessing", "implementing", "signoff", "closed"];
    private static readonly Dictionary<string, int> MoveDay = new() { ["assigned"] = 1, ["assessing"] = 2, ["implementing"] = 4, ["signoff"] = 12, ["closed"] = 14, ["dismissed"] = 1 };
    private const int SavedDay = 3, ActionsDay = 4, DoneDay = 10, DoneDueDay = 12, EvidenceDay = 11, KeyDateDay = 20;
    // The briefed change's key date, after the week's lead (Near) so that the lead stays the lead.
    private const int BriefedKeyDate = Near + 8;

    /// <summary>The bytes of a seeded clean file: a small, well-formed PDF, the same on every run.</summary>
    internal static byte[] SeedEvidencePdf(string name) =>
        Encoding.UTF8.GetBytes($"%PDF-1.4\n% Seeded evidence: {name}\n1 0 obj << /Type /Catalog >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n");

    /// <summary>
    /// The case journeys' own records (CAS-S2 to CAS-S19): each journey's change through the
    /// watch door, then the organisation's case walked to the category the journey starts in,
    /// every move a row of the ledger at its anchored moment, with its assessment, actions and
    /// evidence. A change other than the briefed one was first seen six weeks or more ago, a
    /// day apart, its key date past, so the running week's briefing and "Coming up" read what
    /// they read without them. A clean file's bytes are written to storage under a fixed key.
    /// </summary>
    private static async Task<int> SeedCaseJourneys(Context seed, Settings settings)
    {
        await seed.Sql.Execute("SELECT set_config('cw.library_door', 'watch', true)");
        var terms = await Terms(seed);
        var fi = await seed.Sql.Scalar<Guid>("SELECT id FROM authority WHERE key = 'fi'");
        var adopted = await seed.Sql.Scalar<Guid>("SELECT id FROM change_type WHERE key = 'adopted'");
        var urgencies = await seed.Sql.Map("SELECT key, id FROM urgency");
        var agents = await seed.Sql.Map("SELECT key, id FROM agent");
        DateTime FirstSeen(CaseJourney journey) => journey.ThisWeek ? seed.ThisWeek() : seed.At(-(42 + Array.IndexOf(CaseJourneys, journey)));

        foreach (var journey in CaseJourneys)
        {
            var id = SeedSql.Id("regulatory_change", journey.Key);
            var firstSeen = FirstSeen(journey);
            var seenOn = DateOnly.FromDateTime(firstSeen);
            var keyDate = journey.ThisWeek ? seed.Day(BriefedKeyDate) : seenOn.AddDays(KeyDateDay);
            await seed.Seeded("regulatory_change", id, journey.Key, new
            {
                id,
                stable_key = journey.Key,
                title = journey.Title,
                change_type_suggested = true,
                authority_label = Fi,
                published_on = seenOn.AddDays(-2),
                published_precision = "day",
                summary = "FI's board decided to amend rules in the securities area.",
                so_what_draft = "Confirm the affected process before the date falls due.",
                key_date = keyDate,
                key_date_precision = "day",
                key_date_label = "In force",
                recurrence_rule = "",
                source_label = Fi,
                source_url = "https://www.fi.se/",
                status = "active",
                origin = "agent",
                model = "agent pipeline 0.4",
                first_seen_at = firstSeen,
                authority_id = fi,
                change_type_id = adopted,
                suggested_urgency_id = urgencies[journey.Urgency],
            }, new { stableKey = journey.Key, keyDate });
            // A regime the organisation's scope holds, so the case's cached verdict is the rule's.
            await seed.Sql.Insert("change_term", new { id = SeedSql.Id("change_term", $"{journey.Key}:regime:securities"), confidence = 0.8m, suggested = true, change_id = id, term_id = terms["regime:securities"] });
        }

        // CAS-S10 reads the obligation its change links to before and after the sign-off: the
        // sweeper's suggestion, confirmed by the library confirmer the day after the sighting.
        var signoff = CaseJourneys.Single(j => j.Key == SignoffChange);
        await seed.Sql.Insert("change_obligation", new
        {
            id = SeedSql.Id("change_obligation", $"{SignoffChange}:{SignoffSpotCheckObligation}"),
            origin = "agent",
            confidence = 0.87m,
            confirmed_at = FirstSeen(signoff).AddDays(1),
            change_id = SeedSql.Id("regulatory_change", SignoffChange),
            obligation_id = SeedSql.Id("obligation", SignoffSpotCheckObligation),
            suggested_by_agent_id = agents["watch-sweeper"],
            suggested_by_api_key_id = SeedSql.Id("machine_principal", "watch-sweeper"),
            confirmed_by_agent_id = agents["library-confirmer"],
            confirmed_by_api_key_id = SeedSql.Id("machine_principal", "library-confirmer"),
        });
        await seed.Sql.Execute("SELECT set_config('cw.library_door', '', true)");

        var outOfScope = await seed.Sql.Scalar<Guid>("SELECT id FROM dismissal_reason WHERE key = 'out_of_scope'");
        var signedOff = await seed.Sql.Scalar<Guid>("SELECT id FROM close_reason WHERE key = 'signed_off'");
        var effort = await seed.Sql.Scalar<Guid>("SELECT id FROM effort_size WHERE key = 'm'");
        var officer = seed.Person("complianceOfficer");
        var approver = seed.Person("approver");
        foreach (var journey in CaseJourneys)
        {
            var id = SeedSql.Id("change_case", journey.Key);
            var firstSeen = FirstSeen(journey);
            DateTime Moment(int day) => firstSeen.AddDays(day);
            var path = journey.Status == "dismissed" ? ["new", "dismissed"] : CasePath[..(Array.IndexOf(CasePath, journey.Status) + 1)];
            var triaged = path.Contains("assigned");
            var closed = journey.Status == "closed";
            var dismissed = journey.Status == "dismissed";
            Guid? owner = journey.Owner is null ? null : seed.Person(journey.Owner);
            Guid? requester = journey.RequestedBy is null ? null : seed.Person(journey.RequestedBy);
            var lastMove = path.Length > 1 ? Moment(MoveDay[path[^1]]) : firstSeen;
            // Written once: the ledger is append-only, so a case that is there is left as it is.
            if (!await seed.Seeded("change_case", id, journey.Title, new
                {
                    id,
                    status = journey.Status,
                    urgency_confirmed = triaged,
                    footprint_match = true,
                    so_what_text = "Confirm the affected process before the date falls due.",
                    // A person confirmed the wording when they triaged; an untriaged case keeps the draft.
                    so_what_confirmed = triaged,
                    so_what_confirmed_at = triaged ? Moment(MoveDay["assigned"]) : (DateTime?)null,
                    triaged_at = triaged ? Moment(MoveDay["assigned"]) : (DateTime?)null,
                    dismissed_at = dismissed ? Moment(MoveDay["dismissed"]) : (DateTime?)null,
                    signoff_requested_at = requester is null ? (DateTime?)null : Moment(MoveDay["signoff"]),
                    closed_note = "",
                    closed_at = closed ? Moment(MoveDay["closed"]) : (DateTime?)null,
                    version = path.Length,
                    created_at = firstSeen,
                    updated_at = lastMove,
                    change_id = SeedSql.Id("regulatory_change", journey.Key),
                    close_reason_id = closed ? signedOff : (Guid?)null,
                    dismissed_by_id = dismissed ? officer : (Guid?)null,
                    dismissed_reason_id = dismissed ? outOfScope : (Guid?)null,
                    owner_id = owner,
                    signed_off_by_id = closed ? approver : (Guid?)null,
                    signoff_requested_by_id = requester,
                    so_what_confirmed_by_id = triaged ? officer : (Guid?)null,
                    triaged_by_id = triaged ? officer : (Guid?)null,
                    urgency_id = urgencies[journey.Urgency],
                }, new { status = journey.Status, footprintMatch = true }))
                continue;

            await seed.Sql.Insert("case_transition", new { id = SeedSql.Id("case_transition", $"{journey.Key}:new"), from_status = "", to_status = "new", at = firstSeen, note = "", case_id = id });
            for (var i = 1; i < path.Length; i++)
            {
                var by = path[i] switch { "assigned" or "dismissed" => officer, "closed" => approver, "signoff" => requester, _ => owner };
                await seed.Sql.Insert("case_transition", new
                {
                    id = SeedSql.Id("case_transition", $"{journey.Key}:{path[i]}"), from_status = path[i - 1], to_status = path[i], at = Moment(MoveDay[path[i]]), note = "", by_user_id = by, case_id = id,
                });
            }

            if (path.Contains("assessing"))
                await seed.Sql.Insert("impact_assessment", new
                {
                    id = SeedSql.Id("impact_assessment", journey.Key),
                    applies = "yes",
                    why = "We offer the affected services to retail clients from the Swedish bank.",
                    what_must_change = "Update the process and the client documentation, and brief the teams who run it.",
                    internal_deadline = closed ? DateOnly.FromDateTime(Moment(25)) : seed.Day(30),
                    saved = true,
                    saved_at = Moment(SavedDay),
                    version = 2,
                    case_id = id,
                    effort_id = effort,
                    saved_by_id = owner,
                });

            foreach (var action in journey.Actions ?? [])
                await seed.Sql.Insert("action", new
                {
                    id = SeedSql.Id("action", $"{journey.Key}:{action.Title}"),
                    title = action.Title,
                    due_date = action.Done ? DateOnly.FromDateTime(Moment(DoneDueDay)) : seed.Day(action.DueInDays),
                    done_at = action.Done ? Moment(DoneDay) : (DateTime?)null,
                    created_at = Moment(ActionsDay),
                    version = 1,
                    created_by_id = owner,
                    done_by_id = action.Done ? seed.Person(action.Owner) : (Guid?)null,
                    owner_id = seed.Person(action.Owner),
                    case_id = id,
                });
        }

        var storage = new LocalStorage(settings);
        foreach (var piece in CaseEvidencePieces)
        {
            var journey = CaseJourneys.Single(j => j.Key == piece.Change);
            var caseId = SeedSql.Id("change_case", piece.Change);
            var id = SeedSql.Id("evidence", $"{piece.Change}:{piece.Name}");
            // Attached after the actions were done and before the sign-off request.
            var at = FirstSeen(journey).AddDays(EvidenceDay);
            var file = piece.Url.Length == 0;
            var content = SeedEvidencePdf(piece.Name);
            var key = file ? $"cases/{caseId}/evidence/{id:N}" : "";
            // The audit row names the piece by its id and kind, never by its name, which is content.
            await seed.Seeded("evidence", id, journey.Title, new
            {
                id,
                kind = file ? "file" : "link",
                name = piece.Name,
                storage_key = key,
                url = piece.Url,
                content_hash = file ? "sha256:" + Convert.ToHexStringLower(SHA256.HashData(content)) : "",
                size_bytes = file ? content.LongLength : (long?)null,
                mime_type = file ? "application/pdf" : "",
                uploaded_at = at,
                scan_state = piece.ScanState,
                scanned_at = piece.ScanState == "pending" ? (DateTime?)null : at,
                case_id = caseId,
                uploaded_by_id = seed.Person("owner"),
            }, new { caseId, kind = file ? "file" : "link", scanState = piece.ScanState });
            // An infected file's bytes are deleted on its verdict; a pending one's are there to scan.
            if (file && piece.ScanState != "infected") await storage.Put(key, new MemoryStream(content), "application/pdf", CancellationToken.None);
        }
        return CaseJourneys.Length;
    }
}
