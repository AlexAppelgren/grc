namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    /// <summary>COL-S1: the case a contributor comments on, mentioning the reader.</summary>
    internal const string CommentChange = "chg-e2e-case-comment";
    /// <summary>COL-S9, COL-S12: the case being assessed whose participants and comments the seed writes.</summary>
    internal const string ParticipationChange = "chg-e2e-case-participants";
    /// <summary>COL-S7: the register entry the reader takes part in.</summary>
    internal const string ParticipationObligation = "obl-costs-charges";
    /// <summary>COL-S12: the obligation the seeded comments are on.</summary>
    internal const string CommentedObligation = "obl-dora-ict-register";

    /// <summary>A participant on the entry of `Obligation` or the case of `Change`: a person of the roster or a team, added by the compliance officer.</summary>
    private sealed record Taking(string? Obligation, string? Change, string? Person, string? Team, int AddedDaysAgo);

    /// <summary>
    /// One comment, written `DaysAgo` days and `HoursAgo` hours before the seed's anchor. `Subject`
    /// is the change's stable key for a case and the obligation's for an obligation.
    /// `EditedFrom` is the text an edit replaced ten minutes later; `ReadBy` names the mentioned
    /// people who have read their notification.
    /// </summary>
    private sealed record SeededComment(
        string Key, string SubjectType, string Subject, string Author, string Body, int DaysAgo, int HoursAgo,
        string[]? Mentions = null, string? EditedFrom = null, bool Deleted = false, string[]? ReadBy = null);

    private static readonly Taking[] Participations =
    [
        new(ParticipationObligation, null, "reader", null, 6),
        new(null, ParticipationChange, null, "legal", 3),
        new(null, ParticipationChange, "owner", null, 2),
        new(null, ParticipationChange, "reader", null, 2),
    ];

    // e2e_seed.py's EXPECTED_COMMENTS, for one organisation: comments on a case and an obligation
    // (one edited, one deleted), the reader mentioned on both (one mention read), and a library
    // editor, whose roles read no case, mentioned on the case and told nothing.
    private static readonly SeededComment[] Comments =
    [
        new("case-mapped", "change_case", ParticipationChange, "owner",
            "The reporting fields are mapped. The open questions are listed in the assessment, and the operations team is briefed next week.", 3, 2,
            EditedFrom: "The fields are mapped; the open questions are in the assessment."),
        new("case-question", "change_case", ParticipationChange, "complianceOfficer",
            "Oskar, can you confirm whether the new reporting fields change what we send for securities lending? Ida, for your awareness.", 2, 1,
            Mentions: ["reader", "editor"]),
        new("register-question", "obligation", CommentedObligation, "contributor",
            "Oskar, does the register also need the sub-outsourcing chain for the card processor?", 5, 3,
            Mentions: ["reader"], ReadBy: ["reader"]),
        new("register-wrong-record", "obligation", CommentedObligation, "owner",
            "Posted on the wrong record, please ignore.", 4, 2, Deleted: true),
    ];

    /// <summary>
    /// What the collaboration journeys read (COL-01, COL-04): the reader taking part in a
    /// register entry (COL-S7); a team and two people taking part in a case being assessed
    /// (COL-S9); and comments with their mentions, one revision and the mention notifications
    /// of those whose roles read the record (COL-S12). The cases are SeedCaseJourneys', so this
    /// runs after it. An audit row names a comment by id and never holds its text (COL-S5).
    /// </summary>
    private static async Task<int> SeedCollab(Context seed)
    {
        var officer = seed.Person("complianceOfficer");
        foreach (var taking in Participations)
        {
            var subject = taking.Obligation ?? taking.Change!;
            var id = SeedSql.Id("participant", $"{subject}:{taking.Person ?? taking.Team}");
            Guid? entry = taking.Obligation is null ? null : SeedSql.Id("tenant_obligation", taking.Obligation);
            Guid? @case = taking.Change is null ? null : SeedSql.Id("change_case", taking.Change);
            Guid? person = taking.Person is null ? null : seed.Person(taking.Person);
            Guid? team = taking.Team is null ? null : SeedSql.Id("team", taking.Team);
            await seed.Seeded("participant", id, subject, new
            {
                id,
                added_at = seed.At(-taking.AddedDaysAgo),
                added_by_id = officer,
                case_id = @case,
                team_id = team,
                tenant_obligation_id = entry,
                user_id = person,
            }, new { tenantObligationId = entry, caseId = @case, userId = person, teamId = team });
        }

        foreach (var comment in Comments)
        {
            var id = SeedSql.Id("comment", comment.Key);
            var subjectId = comment.SubjectType == "change_case" ? SeedSql.Id("change_case", comment.Subject) : SeedSql.Id("obligation", comment.Subject);
            var written = seed.At(-comment.DaysAgo).AddHours(-comment.HoursAgo);
            var author = seed.Person(comment.Author);
            var mentioned = (comment.Mentions ?? []).Select(seed.Person).ToArray();
            if (!await seed.Seeded("comment", id, comment.Subject, new
                {
                    id,
                    subject_type = comment.SubjectType,
                    subject_id = subjectId,
                    body = comment.Body,
                    created_at = written,
                    edited_at = comment.EditedFrom is null ? (DateTime?)null : written.AddMinutes(10),
                    deleted_at = comment.Deleted ? written.AddMinutes(5) : (DateTime?)null,
                    author_id = author,
                }, new { commentId = id, mentionUserIds = mentioned }))
                continue;

            if (comment.EditedFrom is not null)
                await seed.Sql.Insert("comment_revision", new
                {
                    id = SeedSql.Id("comment_revision", comment.Key), body = comment.EditedFrom, created_at = written.AddMinutes(10), comment_id = id, edited_by_id = author,
                });
            var title = await seed.Sql.Scalar<string>(comment.SubjectType == "change_case"
                ? "SELECT c.title FROM change_case cc JOIN regulatory_change c ON c.id = cc.change_id WHERE cc.id = @p1"
                : "SELECT t.text FROM obligation_title t WHERE t.obligation_id = @p1 AND t.is_original", subjectId);
            foreach (var mention in comment.Mentions ?? [])
            {
                await seed.Sql.Insert("comment_mention", new { id = SeedSql.Id("comment_mention", $"{comment.Key}:{mention}"), comment_id = id, user_id = seed.Person(mention) });
                // notify() tells only a member whose roles read the record: a library editor reads no case.
                if (comment.SubjectType == "change_case" && seed.Roster.Logins[mention].Roles.Count == 0) continue;
                await seed.Sql.Insert("notification", new
                {
                    id = SeedSql.Id("notification", $"mention:{comment.Key}:{mention}"),
                    kind = "mention",
                    subject_type = comment.SubjectType,
                    subject_id = subjectId,
                    title,
                    created_at = written,
                    read_at = (comment.ReadBy ?? []).Contains(mention) ? written.AddHours(1) : (DateTime?)null,
                    user_id = seed.Person(mention),
                });
            }
        }
        return Participations.Length + Comments.Length;
    }
}
