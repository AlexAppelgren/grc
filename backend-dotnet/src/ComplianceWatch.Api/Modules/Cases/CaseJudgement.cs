using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Cases;

/// <summary>
/// The organisation's own judgement on a change beside its case: the "So what?" (WAT-05,
/// D-66) and which suggested obligations are really affected (CAS-03). Neither writes a
/// library row. Wording is content: never logged or written to an audit value.
/// </summary>
public sealed partial class CaseJudgement(AppDb db, Caller caller, Auditor auditor, CaseCore core, CasesSettings settings)
{
    // --- PUT /changes/{changeId}/so-what and POST /changes/{changeId}/so-what/confirm ---

    /// <summary>The organisation's own wording, replacing the draft. Saving is the decision, so it confirms.</summary>
    public async Task<CasesSoWhat> SaveSoWhat(Guid changeId, CasesSoWhatBody body, CancellationToken ct)
    {
        var text = Field.Text("text", body.Text, 1, 4000);
        return await WriteSoWhat(await core.Load(changeId, forUpdate: true, ct), text, "case.so_what_saved", ct);
    }

    /// <summary>The draft accepted as it stands: the words stay the model's, now stood behind. No draft is 404.</summary>
    public async Task<CasesSoWhat> ConfirmSoWhat(Guid changeId, CancellationToken ct)
    {
        var c = await core.Load(changeId, forUpdate: true, ct);
        if (c.SoWhatText.Length == 0) throw Problems.NotFound();
        return await WriteSoWhat(c, c.SoWhatText, "case.so_what_confirmed", ct);
    }

    private async Task<CasesSoWhat> WriteSoWhat(ChangeCase c, string text, string action, CancellationToken ct)
    {
        var wasConfirmed = c.SoWhatConfirmed;
        c.SoWhatText = text;
        c.SoWhatConfirmed = true;
        c.SoWhatConfirmedById = caller.RequireUserId();
        c.SoWhatConfirmedAt = core.Now;
        // No If-Match here, but the case changed: a workflow write made from an older copy must be told it is stale.
        c.Version += 1;
        c.UpdatedAt = core.Now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(action, CaseCore.SubjectType, c.Id, c.Change.Title,
            $"{caller.Label} settled what a change means for this company.",
            Before: new { soWhatConfirmed = wasConfirmed }, After: new { soWhatConfirmed = true, characters = text.Length }), ct);
        return new CasesSoWhat(c.Id, c.ChangeId, text, true, c.SoWhatConfirmedAt, caller.Label, false);
    }

    // --- POST and DELETE /changes/{changeId}/case/obligation-links ---

    /// <summary>
    /// Records whether an obligation the library links to the change is really affected for
    /// the organisation: accepted, or removed (stored, never deleted). An unknown or retired
    /// obligation answers 404 and stores nothing.
    /// </summary>
    public async Task<CasesObligationLink> DecideLink(Guid changeId, Guid obligationId, string decision, CancellationToken ct)
    {
        var c = await core.Load(changeId, forUpdate: true, ct);
        var obligation = await db.Obligations.Where(o => o.Id == obligationId && o.Status == "active")
            .Select(o => new { o.StableKey, o.RefLabel, o.Instrument.ShortName, o.Instrument.OfficialRef }).FirstOrDefaultAsync(ct)
            ?? throw Problems.NotFound();
        var titles = await db.ObligationTitles.Where(t => t.ObligationId == obligationId)
            .Select(t => new LabelRow { Key = "", Language = t.LanguageId, Text = t.Text, IsOriginal = t.IsOriginal }).ToListAsync(ct);
        var title = CaseCore.Label(titles, await core.LanguageOrder(ct), obligation.StableKey);
        var row = await db.CaseObligationLinks.AsTracking().FirstOrDefaultAsync(l => l.CaseId == c.Id && l.ObligationId == obligationId, ct);
        object before = row is null ? new { } : new { decision = row.Decision };
        if (row is null)
        {
            row = new CaseObligationLink { Id = Guid.CreateVersion7(), CaseId = c.Id, ObligationId = obligationId };
            db.CaseObligationLinks.Add(row);
        }
        row.Decision = decision;
        row.DecidedById = caller.RequireUserId();
        row.DecidedAt = core.Now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("case.obligation_link_decided", "case_obligation_link", row.Id, title,
            $"{caller.Label} decided whether an obligation is affected for this company.", Before: before,
            After: new { decision, obligationId = obligationId.ToString(), changeId = changeId.ToString() }), ct);
        return new CasesObligationLink(obligationId, title, ShownShortName(obligation.ShortName, obligation.OfficialRef, settings.InstrumentShortNameMaxWords),
            obligation.RefLabel, decision, row.DecidedAt, caller.Label);
    }

    // --- An instrument's name on screen (D-133) ---

    [GeneratedRegex(@"^(?<kind>[A-ZÆØÅ]{2,4}) nr\.? (?<number>\d+) af \d{1,2}/\d{1,2}/(?<year>\d{4})$")]
    private static partial Regex Danish();

    [GeneratedRegex(@"\((?<union>EU|EC|EEC)\)(?: No)? (?<number>\d+/\d+)$")]
    private static partial Regex UnionAct();

    [GeneratedRegex(@"Directive (?<number>\d{4}/\d+)/(?<union>EU|EC|EEC)$")]
    private static partial Regex UnionDirective();

    [GeneratedRegex(@"^CELEX 3(?<year>\d{4})[RLD](?<number>\d{4})$")]
    private static partial Regex Celex();

    private static int Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>
    /// The short name, when it is at most maxWords words, else a compact form of the official
    /// reference built only from what the reference says, else the short name. Nothing is stored.
    /// </summary>
    public static string ShownShortName(string shortName, string officialRef, int maxWords)
    {
        if (Words(shortName) <= maxWords) return shortName;
        var reference = officialRef.Trim();
        if (Danish().Match(reference) is { Success: true } danish)
            return $"{danish.Groups["kind"].Value} {danish.Groups["number"].Value}/{danish.Groups["year"].Value}";
        if (UnionAct().Match(reference) is { Success: true } act) return $"{act.Groups["union"].Value} {act.Groups["number"].Value}";
        if (UnionDirective().Match(reference) is { Success: true } directive)
            return $"{directive.Groups["union"].Value} {directive.Groups["number"].Value}";
        if (Celex().Match(reference) is { Success: true } celex)
            return $"EU {celex.Groups["year"].Value}/{int.Parse(celex.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture)}";
        if (reference.Length > 0 && Words(reference) <= maxWords) return reference;
        return shortName;
    }
}

/// <summary>
/// The library's draft "So what?" reaching the case (WAT-05, D-66): a run filed or improved a
/// change's drafted wording, so an untouched copy is brought up to it in one statement, with
/// one audit row naming how many moved. A confirmed or rewritten copy is left alone; a change
/// with no case yet gets the draft when its case opens.
/// </summary>
public sealed class SoWhatDraftApplied(AppDb db, Auditor auditor) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = ["regulatory_change.so_what_drafted"];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        var changeId = await db.AuditEvents.Where(a => a.Id == evt.AuditEventId).Select(a => a.SubjectId).SingleAsync(ct);
        var change = await db.RegulatoryChanges.Where(r => r.Id == changeId).Select(r => new { r.Id, r.Title, r.SoWhatDraft }).FirstOrDefaultAsync(ct);
        if (change is null) return;
        var moved = await db.Database.ExecuteSqlAsync($"""
            UPDATE change_case SET so_what_text = {change.SoWhatDraft}
            WHERE change_id = {change.Id} AND NOT so_what_confirmed AND so_what_text <> {change.SoWhatDraft}
            """, ct);
        if (moved > 0)
            await auditor.Record(new AuditEntry("case.so_what_draft_applied", "regulatory_change", change.Id, change.Title,
                "A drafted answer to “So what?” arrived for a change.", After: new { casesUpdated = moved },
                Actor: Actor.System("so-what-drafted")), ct);
    }
}
