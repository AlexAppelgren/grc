using ComplianceWatch.Data;
using ComplianceWatch.Modules.Governance;
using ComplianceWatch.Platform.Auth;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// The register entry with what the obligation page's panels show on load (REG-04), so the
/// page opens in one call: each part the first page its own route would give, and each part
/// gated by the permission its own route takes.
/// </summary>
public sealed class Panels(
    AppDb db, Caller caller, RegisterReading reading, EntryLogic entries, GapsLogic gaps, LinksLogic links, UnitsLogic units,
    Watch.ReadingLogic watch, RegisterSettings settings, TimeProvider clock)
{
    private const int FirstPage = 20;
    private const int WholeList = 100;

    public async Task<RegisterEntryWithPanels> Read(Guid obligationId, CancellationToken ct)
    {
        var e = await entries.Read(obligationId, ct);
        var panels = new RegisterPanels(
            await reading.SpannedOf(obligationId, ct),
            await gaps.ObligationPage(obligationId, (WholeList, 0), ct),
            await entries.Assessments(obligationId, (FirstPage, 0), ct),
            await links.Page(obligationId, (FirstPage, 0), ct),
            await Units(obligationId, e, ct),
            await Participants(obligationId, ct),
            caller.Has(Permissions.ProblemsReport) ? await ProblemReports(obligationId, ct) : null,
            caller.Has(Permissions.WatchRead) ? await watch.ObligationChanges(obligationId, (FirstPage, 0), ct) : null,
            caller.Has(Permissions.LibraryRead) ? await Comments(obligationId, ct) : null);
        return new RegisterEntryWithPanels(e.ObligationId, e.Applicability, e.ApplicabilityReason, e.ApplicabilityDecidedAt, e.ApplicabilityDecidedBy,
            e.ComplianceStatus, e.StatusNote, e.RiskRating, e.FirstLineOwner, e.ComplianceContact, e.OwnerTeam, e.Process, e.System,
            e.EvidenceLocation, e.NextReviewDate, e.Entities, e.Version, e.UpdatedAt, e.Interpretation, panels);
    }

    private async Task<RegisterPanelUnits?> Units(Guid obligationId, RegisterEntry entry, CancellationToken ct)
    {
        var entity = entry.Entities.FirstOrDefault(row => row.Applicability == "applies")?.OrgUnitId;
        if (entity is null || !(await reading.Heading(obligationId, ct)).UnderStandard) return null;
        return new RegisterPanelUnits(entity.Value, await units.Page(obligationId, entity, (WholeList, 0), ct));
    }

    private async Task<CollabParticipantPage> Participants(Guid obligationId, CancellationToken ct)
    {
        var live = db.Participants.Where(p => p.TenantObligation!.ObligationId == obligationId && p.RemovedAt == null);
        var rows = await live.Include(p => p.User).Include(p => p.AddedBy).OrderBy(p => p.AddedAt).ThenBy(p => p.Id).Take(WholeList).ToListAsync(ct);
        var teams = await reading.Vocab("team", rows.Select(p => p.TeamId).OfType<Guid>(), ct);
        return new CollabParticipantPage(
            [.. rows.Select(p => new CollabParticipant(p.Id, RegisterReading.Person(p.User), p.TeamId is { } t ? teams[t] : null,
                RegisterReading.Person(p.AddedBy)!, p.AddedAt))],
            await live.CountAsync(ct));
    }

    private async Task<ProblemReportPage> ProblemReports(Guid obligationId, CancellationToken ct)
    {
        var reports = db.ProblemReports.Where(r => r.SubjectType == "obligation" && r.SubjectId == obligationId);
        if (!caller.Has(Permissions.ProposalsCreate)) reports = reports.Where(r => r.ReporterId == caller.UserId);
        var rows = await reports.Include(r => r.Reporter).Include(r => r.ClosedBy).OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Take(FirstPage).ToListAsync(ct);
        var heading = await reading.Heading(obligationId, ct);
        return new ProblemReportPage(
            [.. rows.Select(r =>
            {
                var closed = r.Status != "open";
                return new ProblemReportRow(r.Id, r.SubjectType, r.SubjectId, heading.Title, heading.Subject,
                    Description: r.Text, VersionNumber: r.VersionNumber, Language: r.LanguageId, Reporter: RegisterReading.Person(r.Reporter)!,
                    Status: r.Status, CreatedAt: r.CreatedAt, ClosedBy: closed ? RegisterReading.Person(r.ClosedBy) : null, ClosedAt: r.ClosedAt,
                    ResolutionNote: closed ? r.ResolutionNote : null);
            })],
            await reports.CountAsync(ct));
    }

    private async Task<CollabCommentPage> Comments(Guid obligationId, CancellationToken ct)
    {
        var all = db.Comments.Where(c => c.SubjectType == "obligation" && c.SubjectId == obligationId);
        var rows = await all.Include(c => c.Author).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Take(FirstPage).ToListAsync(ct);
        var ids = rows.Select(c => c.Id).ToList();
        var mentions = (await db.CommentMentions.Where(m => ids.Contains(m.CommentId)).Include(m => m.User).ToListAsync(ct))
            .ToLookup(m => m.CommentId, m => new NamedRef(m.UserId, m.User.Name));
        var now = clock.GetUtcNow().UtcDateTime;
        var me = caller.UserId;
        return new CollabCommentPage(
            [.. rows.Select(c => new CollabComment(c.Id, c.SubjectType, c.SubjectId, new NamedRef(c.AuthorId, c.Author.Name),
                c.DeletedAt is null ? c.Body : null, [.. mentions[c.Id]], c.CreatedAt, c.EditedAt, c.DeletedAt,
                c.AuthorId == me && c.DeletedAt is null && now <= c.CreatedAt.AddMinutes(settings.CommentEditMinutes),
                c.AuthorId == me && c.DeletedAt is null))],
            await all.CountAsync(ct));
    }
}
