using System.Globalization;
using System.Text;
using ComplianceWatch.Data;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Cases;

/// <summary>
/// The case file: one case's whole story as text that stands alone (CAS-07). An auditor reads
/// it without the product, so it says everything in words: the change and its source, the
/// "So what?", the assessment, every action, every piece of evidence with hash and scan, the
/// sign-off with both people and the step-up, the dismissal or close, every move and every
/// participant. Removed items are printed and marked, never left out. An unconfirmed "So
/// what?" is labelled as the AI's draft. Written from the catalog below in the reader's
/// language (English fallback); times in the organisation's zone with the offset. Reads only.
/// </summary>
public sealed class CaseFile(AppDb db, CaseCore core)
{
    private static readonly Dictionary<string, Dictionary<string, string>> Texts = new()
    {
        ["en"] = new()
        {
            ["heading"] = "Case file: {title}",
            ["identifier"] = "Identifier: {value}",
            ["authority"] = "Authority: {value}",
            ["published"] = "Published: {value}",
            ["key_date"] = "{label}: {value}",
            ["key_date_default"] = "Key date",
            ["source"] = "Source: {label} ({url})",
            ["stage"] = "Stage: {value}",
            ["stage_detail"] = "Stage: {value} ({detail})",
            ["urgency"] = "Urgency: {value}",
            ["urgency_suggested"] = "Urgency: {value}, suggested and not yet confirmed by a person",
            ["owner"] = "Owner: {name}",
            ["triaged"] = "Triaged by {name} on {at}",
            ["so_what"] = "So what?",
            ["so_what_confirmed"] = "Confirmed by {name} on {at}.",
            ["so_what_draft"] = "Draft written by an AI agent. Nobody at the bank has confirmed it.",
            ["so_what_none"] = "Nobody has written what this change means for the bank.",
            ["assessment"] = "Assessment",
            ["applies"] = "Does it apply: {value}",
            ["why"] = "Why: {value}",
            ["what_must_change"] = "What must change: {value}",
            ["deadline"] = "Internal deadline: {value}",
            ["effort"] = "Effort: {value}",
            ["contributors"] = "Contributing teams: {value}",
            ["assessment_saved"] = "Saved by {name} on {at}.",
            ["assessment_none"] = "No assessment has been saved.",
            ["participants"] = "Participants",
            ["participant_person"] = "- {name}",
            ["participant_team"] = "- {name} (team)",
            ["participant_added"] = "  Added by {name} on {at}.",
            ["participant_removed"] = "  Took part until {at}, removed by {name}.",
            ["participants_none"] = "Nobody was named as taking part.",
            ["actions"] = "Actions",
            ["action_line"] = "- {title}",
            ["action_owner"] = "  Owner: {name}. Due: {due}.",
            ["action_done"] = "  Done by {name} on {at}.",
            ["action_open"] = "  Not done yet.",
            ["action_removed"] = "  Removed by {name} on {at}. It is no longer part of the plan.",
            ["actions_none"] = "No actions were planned.",
            ["evidence"] = "Evidence",
            ["evidence_line"] = "- {name} ({kind})",
            ["evidence_added"] = "  Added by {name} on {at}.",
            ["evidence_hash"] = "  Content hash (SHA-256): {value}",
            ["evidence_url"] = "  Address: {value}",
            ["evidence_scan"] = "  Malware scan: {value}",
            ["evidence_scan_at"] = "  Malware scan: {value}, {at}",
            ["evidence_removed"] = "  Removed on {at}. It no longer counts as evidence.",
            ["evidence_none"] = "No evidence was added.",
            ["signoff"] = "Sign-off",
            ["signoff_requested"] = "Requested by {name} on {at}.",
            ["signoff_by"] = "Signed off by {name} on {at}.",
            ["signoff_step_up"] = "Confirmed by signing in again, reference {value}.",
            ["signoff_none"] = "Sign-off has not been requested.",
            ["outcome"] = "Outcome",
            ["closed"] = "Closed on {at}. Reason: {reason}.",
            ["closed_note"] = "Note: {value}",
            ["dismissed"] = "Dismissed by {name} on {at}. Reason: {reason}.",
            ["open"] = "The case is still open.",
            ["history"] = "History",
            ["move"] = "- {at}: {from_stage} to {to_stage}, by {name}",
            ["move_first"] = "- {at}: opened in {to_stage}",
            ["move_note"] = "  Note: {value}",
            ["nobody"] = "the system",
            ["none"] = "not set",
            ["new"] = "Needs triage",
            ["assigned"] = "Assigned",
            ["assessing"] = "Assessing",
            ["implementing"] = "Implementing",
            ["signoff_stage"] = "Waiting for sign-off",
            ["closed_stage"] = "Closed",
            ["dismissed_stage"] = "Dismissed",
            ["yes"] = "Yes",
            ["partly"] = "Partly",
            ["no"] = "No",
            ["file"] = "file",
            ["link"] = "link",
            ["reference"] = "reference to an internal document",
            ["pending"] = "not scanned yet",
            ["clean"] = "passed",
            ["infected"] = "malware found",
            ["error"] = "could not be scanned",
        },
        ["sv"] = new()
        {
            ["heading"] = "Ärendeakt: {title}",
            ["identifier"] = "Identitet: {value}",
            ["authority"] = "Myndighet: {value}",
            ["published"] = "Publicerad: {value}",
            ["key_date"] = "{label}: {value}",
            ["key_date_default"] = "Viktigt datum",
            ["source"] = "Källa: {label} ({url})",
            ["stage"] = "Steg: {value}",
            ["stage_detail"] = "Steg: {value} ({detail})",
            ["urgency"] = "Brådska: {value}",
            ["urgency_suggested"] = "Brådska: {value}, föreslagen och ännu inte bekräftad av en person",
            ["owner"] = "Ansvarig: {name}",
            ["triaged"] = "Triagerad av {name} {at}",
            ["so_what"] = "Vad betyder det för oss?",
            ["so_what_confirmed"] = "Bekräftad av {name} {at}.",
            ["so_what_draft"] = "Utkast skrivet av en AI-agent. Ingen på banken har bekräftat det.",
            ["so_what_none"] = "Ingen har skrivit vad ändringen betyder för banken.",
            ["assessment"] = "Bedömning",
            ["applies"] = "Gäller det oss: {value}",
            ["why"] = "Varför: {value}",
            ["what_must_change"] = "Vad som måste ändras: {value}",
            ["deadline"] = "Intern tidsgräns: {value}",
            ["effort"] = "Arbetsinsats: {value}",
            ["contributors"] = "Bidragande team: {value}",
            ["assessment_saved"] = "Sparad av {name} {at}.",
            ["assessment_none"] = "Ingen bedömning har sparats.",
            ["participants"] = "Deltagare",
            ["participant_person"] = "- {name}",
            ["participant_team"] = "- {name} (team)",
            ["participant_added"] = "  Tillagd av {name} {at}.",
            ["participant_removed"] = "  Deltog till {at}, borttagen av {name}.",
            ["participants_none"] = "Ingen har angetts som deltagare.",
            ["actions"] = "Åtgärder",
            ["action_line"] = "- {title}",
            ["action_owner"] = "  Ansvarig: {name}. Klar senast: {due}.",
            ["action_done"] = "  Klar, markerad av {name} {at}.",
            ["action_open"] = "  Inte klar ännu.",
            ["action_removed"] = "  Borttagen av {name} {at}. Den ingår inte längre i planen.",
            ["actions_none"] = "Inga åtgärder planerades.",
            ["evidence"] = "Underlag",
            ["evidence_line"] = "- {name} ({kind})",
            ["evidence_added"] = "  Tillagt av {name} {at}.",
            ["evidence_hash"] = "  Kontrollsumma (SHA-256): {value}",
            ["evidence_url"] = "  Adress: {value}",
            ["evidence_scan"] = "  Skanning mot skadlig kod: {value}",
            ["evidence_scan_at"] = "  Skanning mot skadlig kod: {value}, {at}",
            ["evidence_removed"] = "  Borttaget {at}. Det räknas inte längre som underlag.",
            ["evidence_none"] = "Inget underlag lades till.",
            ["signoff"] = "Godkännande",
            ["signoff_requested"] = "Begärt av {name} {at}.",
            ["signoff_by"] = "Godkänt av {name} {at}.",
            ["signoff_step_up"] = "Bekräftat med en ny inloggning, referens {value}.",
            ["signoff_none"] = "Godkännande har inte begärts.",
            ["outcome"] = "Utfall",
            ["closed"] = "Stängt {at}. Skäl: {reason}.",
            ["closed_note"] = "Anteckning: {value}",
            ["dismissed"] = "Avfärdat av {name} {at}. Skäl: {reason}.",
            ["open"] = "Ärendet är fortfarande öppet.",
            ["history"] = "Historik",
            ["move"] = "- {at}: {from_stage} till {to_stage}, av {name}",
            ["move_first"] = "- {at}: öppnat i {to_stage}",
            ["move_note"] = "  Anteckning: {value}",
            ["nobody"] = "systemet",
            ["none"] = "inte angivet",
            ["new"] = "Behöver triageras",
            ["assigned"] = "Tilldelat",
            ["assessing"] = "Bedöms",
            ["implementing"] = "Genomförs",
            ["signoff_stage"] = "Väntar på godkännande",
            ["closed_stage"] = "Stängt",
            ["dismissed_stage"] = "Avfärdat",
            ["yes"] = "Ja",
            ["partly"] = "Delvis",
            ["no"] = "Nej",
            ["file"] = "fil",
            ["link"] = "länk",
            ["reference"] = "hänvisning till ett internt dokument",
            ["pending"] = "inte skannat ännu",
            ["clean"] = "godkänd",
            ["infected"] = "skadlig kod hittad",
            ["error"] = "kunde inte skannas",
        },
    };

    /// <summary>A category's catalog key: three of them share a word with a heading or an outcome.</summary>
    private static readonly Dictionary<string, string> Stage = new()
    {
        ["signoff"] = "signoff_stage", ["closed"] = "closed_stage", ["dismissed"] = "dismissed_stage",
    };

    /// <summary>
    /// The case for this change as its file, in the caller's language or the named reader's. A
    /// change with no case answers 404 before anything else is read.
    /// </summary>
    public async Task<string> Write(Guid changeId, CancellationToken ct, Guid? readerId = null)
    {
        var c = await db.ChangeCases.Include(x => x.Change).FirstOrDefaultAsync(x => x.ChangeId == changeId, ct)
                ?? throw Problems.NotFound();
        var order = await core.LanguageOrder(ct, readerId);
        var texts = order.Where(Texts.ContainsKey).Select(code => Texts[code]).FirstOrDefault() ?? Texts["en"];
        var (zone, _) = await core.OrgClock(ct);
        var names = await core.Names([c.OwnerId, c.TriagedById, c.SoWhatConfirmedById, c.DismissedById, c.SignoffRequestedById, c.SignedOffById], ct);
        var w = new Writer(texts, zone);
        string Person(Guid? id) => w.Name(names(id)?.Name);
        async Task<string> Label(VocabList list, Guid id) => (await core.Ref(list, id, order, ct))!.Label;

        // The change
        var change = c.Change;
        w.Say("heading", ("title", change.Title));
        w.Say("identifier", ("value", change.StableKey));
        w.Say("authority", ("value", change.AuthorityLabel));
        w.Say("published", ("value", w.Day(change.PublishedOn)));
        if (change.KeyDate is { } keyDate)
            w.Say("key_date", ("label", change.KeyDateLabel.Length > 0 ? change.KeyDateLabel : texts["key_date_default"]), ("value", Iso(keyDate)));
        w.Say("source", ("label", change.SourceLabel), ("url", change.SourceUrl));
        if (c.SubStatusId is { } sub) w.Say("stage_detail", ("value", w.Word(c.Status)), ("detail", await Label(VocabList.SubStatus, sub)));
        else w.Say("stage", ("value", w.Word(c.Status)));
        w.Say(c.UrgencyConfirmed ? "urgency" : "urgency_suggested", ("value", await Label(VocabList.Urgency, c.UrgencyId)));
        if (c.OwnerId is not null) w.Say("owner", ("name", Person(c.OwnerId)));
        if (c.TriagedAt is { } triagedAt) w.Say("triaged", ("name", Person(c.TriagedById)), ("at", w.At(triagedAt)));

        // So what?
        w.Section("so_what");
        if (c.SoWhatText.Length == 0) w.Say("so_what_none");
        else
        {
            w.Line(c.SoWhatText);
            if (c.SoWhatConfirmed && c.SoWhatConfirmedAt is { } confirmedAt)
                w.Say("so_what_confirmed", ("name", Person(c.SoWhatConfirmedById)), ("at", w.At(confirmedAt)));
            else w.Say("so_what_draft");
        }

        // The assessment
        var taking = await db.Participants.Where(p => p.CaseId == c.Id).OrderBy(p => p.AddedAt).ThenBy(p => p.Id)
            .Select(p => new
            {
                p.TeamId, p.AddedAt, p.RemovedAt,
                User = p.User == null ? null : p.User.Name, AddedBy = p.AddedBy.Name, RemovedBy = p.RemovedBy == null ? null : p.RemovedBy.Name,
            }).ToListAsync(ct);
        w.Section("assessment");
        var assessment = await db.ImpactAssessments.Where(a => a.CaseId == c.Id && a.Saved)
            .Select(a => new { a.Applies, a.Why, a.WhatMustChange, a.InternalDeadline, a.EffortId, a.SavedAt, SavedBy = a.SavedBy == null ? null : a.SavedBy.Name })
            .FirstOrDefaultAsync(ct);
        if (assessment is { SavedAt: { } savedAt })
        {
            w.Say("applies", ("value", w.Word(assessment.Applies)));
            w.Say("why", ("value", assessment.Why));
            w.Say("what_must_change", ("value", assessment.WhatMustChange.Length > 0 ? assessment.WhatMustChange : texts["none"]));
            w.Say("deadline", ("value", w.Day(assessment.InternalDeadline)));
            w.Say("effort", ("value", assessment.EffortId is { } effort ? await Label(VocabList.Effort, effort) : texts["none"]));
            w.Say("assessment_saved", ("name", w.Name(assessment.SavedBy)), ("at", w.At(savedAt)));
        }
        else w.Say("assessment_none");
        var teams = new List<string>();
        foreach (var p in taking.Where(p => p.TeamId is not null && p.RemovedAt is null)) teams.Add(await Label(VocabList.Team, p.TeamId!.Value));
        w.Say("contributors", ("value", teams.Count > 0 ? string.Join(", ", teams) : texts["none"]));

        // Participants
        w.Section("participants");
        if (taking.Count == 0) w.Say("participants_none");
        foreach (var p in taking)
        {
            if (p.TeamId is { } team) w.Say("participant_team", ("name", await Label(VocabList.Team, team)));
            else w.Say("participant_person", ("name", w.Name(p.User)));
            w.Say("participant_added", ("name", w.Name(p.AddedBy)), ("at", w.At(p.AddedAt)));
            if (p.RemovedAt is { } removedAt) w.Say("participant_removed", ("at", w.At(removedAt)), ("name", w.Name(p.RemovedBy)));
        }

        // Actions
        w.Section("actions");
        var actions = await db.CaseActions.Where(a => a.CaseId == c.Id).OrderBy(a => a.DueDate).ThenBy(a => a.CreatedAt).ThenBy(a => a.Id)
            .Select(a => new
            {
                a.Title, a.DueDate, a.DoneAt, a.RemovedAt, Owner = a.Owner.Name,
                DoneBy = a.DoneBy == null ? null : a.DoneBy.Name, RemovedBy = a.RemovedBy == null ? null : a.RemovedBy.Name,
            }).ToListAsync(ct);
        if (actions.Count == 0) w.Say("actions_none");
        foreach (var a in actions)
        {
            w.Say("action_line", ("title", a.Title));
            w.Say("action_owner", ("name", a.Owner), ("due", Iso(a.DueDate)));
            if (a.DoneAt is { } doneAt) w.Say("action_done", ("name", w.Name(a.DoneBy)), ("at", w.At(doneAt)));
            else w.Say("action_open");
            if (a.RemovedAt is { } removedAt) w.Say("action_removed", ("name", w.Name(a.RemovedBy)), ("at", w.At(removedAt)));
        }

        // Evidence
        w.Section("evidence");
        var pieces = await db.Evidences.Where(e => e.CaseId == c.Id).OrderBy(e => e.UploadedAt).ThenBy(e => e.Id)
            .Select(e => new { e.Name, e.Kind, e.UploadedAt, e.ContentHash, e.Url, e.ScanState, e.ScannedAt, e.RemovedAt, Uploader = e.UploadedBy.Name })
            .ToListAsync(ct);
        if (pieces.Count == 0) w.Say("evidence_none");
        foreach (var e in pieces)
        {
            w.Say("evidence_line", ("name", e.Name), ("kind", w.Word(e.Kind)));
            w.Say("evidence_added", ("name", w.Name(e.Uploader)), ("at", w.At(e.UploadedAt)));
            if (e.ContentHash.Length > 0) w.Say("evidence_hash", ("value", e.ContentHash));
            if (e.Url.Length > 0) w.Say("evidence_url", ("value", e.Url));
            if (e.Kind == "file")
            {
                if (e.ScannedAt is { } scannedAt) w.Say("evidence_scan_at", ("value", w.Word(e.ScanState)), ("at", w.At(scannedAt)));
                else w.Say("evidence_scan", ("value", w.Word(e.ScanState)));
            }
            if (e.RemovedAt is { } removedAt) w.Say("evidence_removed", ("at", w.At(removedAt)));
        }

        // Sign-off, with the step-up its latest step-up audit row names
        w.Section("signoff");
        if (c.SignoffRequestedAt is not { } requestedAt) w.Say("signoff_none");
        else
        {
            w.Say("signoff_requested", ("name", Person(c.SignoffRequestedById)), ("at", w.At(requestedAt)));
            if (c.SignedOffById is not null && c.ClosedAt is { } signedAt)
            {
                w.Say("signoff_by", ("name", Person(c.SignedOffById)), ("at", w.At(signedAt)));
                var stepUp = await db.AuditEvents.Where(a => a.SubjectType == CaseCore.SubjectType && a.SubjectId == c.Id && a.StepUpEventId != null)
                    .OrderByDescending(a => a.Created).ThenByDescending(a => a.Id).Select(a => a.StepUpEventId).FirstOrDefaultAsync(ct);
                if (stepUp is not null) w.Say("signoff_step_up", ("value", stepUp.Value.ToString()));
            }
        }

        // Outcome
        w.Section("outcome");
        if (c.Status == Category.Dismissed && c.DismissedReasonId is { } dismissedReason && c.DismissedAt is { } dismissedAt)
            w.Say("dismissed", ("name", Person(c.DismissedById)), ("at", w.At(dismissedAt)), ("reason", await Label(VocabList.DismissalReason, dismissedReason)));
        else if (c.Status == Category.Closed && c.ClosedAt is { } closedAt)
        {
            w.Say("closed", ("at", w.At(closedAt)), ("reason", c.CloseReasonId is { } reason ? await Label(VocabList.CloseReason, reason) : texts["none"]));
            if (c.ClosedNote.Length > 0) w.Say("closed_note", ("value", c.ClosedNote));
        }
        else w.Say("open");

        // History
        w.Section("history");
        var moves = await db.CaseTransitions.Where(t => t.CaseId == c.Id).OrderBy(t => t.At).ThenBy(t => t.Id)
            .Select(t => new { t.FromStatus, t.ToStatus, t.At, t.Note, By = t.ByUser == null ? null : t.ByUser.Name }).ToListAsync(ct);
        foreach (var m in moves)
        {
            if (m.FromStatus.Length > 0)
                w.Say("move", ("at", w.At(m.At)), ("from_stage", w.Word(m.FromStatus)), ("to_stage", w.Word(m.ToStatus)), ("name", w.Name(m.By)));
            else w.Say("move_first", ("at", w.At(m.At)), ("to_stage", w.Word(m.ToStatus)));
            if (m.Note.Length > 0) w.Say("move_note", ("value", m.Note));
        }
        return w.Text();
    }

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The lines of one file, the catalog and the organisation's clock.</summary>
    private sealed class Writer(Dictionary<string, string> texts, TimeZoneInfo zone)
    {
        private readonly StringBuilder lines = new();

        public void Line(string text) => lines.Append(text).Append('\n');

        public void Say(string key, params (string Name, string Value)[] values)
        {
            var text = texts[key];
            foreach (var (name, value) in values) text = text.Replace("{" + name + "}", value, StringComparison.Ordinal);
            Line(text);
        }

        public void Section(string key)
        {
            Line("");
            Line(texts[key]);
            Line(new string('=', texts[key].Length));
        }

        public string Word(string key) => texts[Stage.GetValueOrDefault(key, key)];

        /// <summary>A moment in the organisation's zone, as Python's "%Y-%m-%d %H:%M UTC%:z".</summary>
        public string At(DateTime utc)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
            var offset = zone.GetUtcOffset(local);
            return local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                   + " UTC" + (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        }

        public string Name(string? name) => name ?? texts["nobody"];

        public string Day(DateOnly? day) => day is { } d ? Iso(d) : texts["none"];

        public string Text() => lines.ToString();
    }
}
