using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Platform.Http;
using System.ComponentModel;
using ComplianceWatch.Modules.Collab;
using ComplianceWatch.Modules.Watch;

namespace ComplianceWatch.Modules.Home;

// Today's and My work's records; the watch feed's row, roadmap item and briefing shapes are the Watch module's.

[Description("The source panel's figures.")]
public sealed record HomeSourceHealth(
    [property: Description("Active sources read on time, 0 or more.")] int Checked,
    [property: Description("Active sources, 0 or more.")] int Total,
    [property: Description("The active sources that failed or are overdue.")] IReadOnlyList<WatchSourceCoverage> Failed);

[Description("How the in-scope obligations stand.")]
public sealed record HomeStanding(
    [property: Description("Obligations that apply, 0 or more.")] int Applying,
    [property: Description("Of those, compliant.")] int Compliant,
    [property: Description("Of those, partly compliant.")] int Partly,
    [property: Description("Of those, with a gap.")] int Gap,
    [property: Description("Of those, not assessed.")] int NotAssessed,
    [property: Description("Open or remediating gaps on in-scope obligations.")] int OpenGaps);

[Description("Everything the timeline home shows.")]
public sealed record Home(
    [property: Description("Today in the organisation's time zone.")] DateOnly Date,
    [property: Description("The next roadmap items, at most HOME_COMING_UP_ITEMS (5 by default).")] IReadOnlyList<HomeRoadmapItem> ComingUp,
    [property: Description("How many roadmap items there are in all, 0 or more.")] int RoadmapCount,
    [property: Description("The week's lead change, or null in a quiet week or without watch.read.")] WatchChangeRow? Lead,
    [property: Description("How many items this week's briefing holds, or null without watch.read.")] int? BriefingCount,
    [property: Description("The source panel, or null without watch.read.")] HomeSourceHealth? Sources,
    [property: Description("The standing panel, or null without register.read.")] HomeStanding? Standing);

[Description("The date that put a row in its section.")]
public sealed record HomeWorkDate(
    [property: Description("The date.")] DateOnly Value,
    [property: Description("review, gap_target, duty_due, internal_deadline, action_due, key_date, linked, version_applied or commented."), AllowedValues("review", "gap_target", "duty_due", "internal_deadline", "action_due", "key_date", "linked", "version_applied", "commented")] string Kind,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string Precision);

[Description("The obligation a change's row is listed through.")]
public sealed record HomeWorkVia(
    [property: Description("The obligation.")] Guid ObligationId,
    [property: Description("Its title.")] string Title);

[Description("Why a row is on the list.")]
public sealed record HomeWorkReason(
    [property: Description("owner or participant."), AllowedValues("owner", "participant")] string Reason,
    [property: Description("Who.")] HomeWorkWho Who,
    [property: Description("The obligation a change is listed through, or null.")] HomeWorkVia? Via);

[Description("The record a row names.")]
public sealed record HomeWorkSubject(
    [property: Description("The obligation, or null.")] Guid? ObligationId,
    [property: Description("The change, or null.")] Guid? ChangeId,
    [property: Description("The internal item, or null.")] Guid? InternalItemId,
    [property: Description("Its title.")] string Title);

[Description("One row of My work.")]
public sealed record HomeWorkItem(
    [property: Description("overdue, due_soon, aware or open."), AllowedValues("overdue", "due_soon", "aware", "open")] string Bucket,
    [property: Description("tenant_obligation, internal_item or change_case."), AllowedValues("tenant_obligation", "internal_item", "change_case")] string ItemKind,
    [property: Description("The record.")] HomeWorkSubject Subject,
    [property: Description("The legal entity the date belongs to, or null.")] NamedRef? Entity,
    [property: Description("The date shown, or null.")] HomeWorkDate? Date,
    [property: Description("Why it is listed.")] IReadOnlyList<HomeWorkReason> Reasons,
    [property: Description("The compliance status of a register row, or null.")] VocabRef? Status,
    [property: Description("The case's urgency, or null.")] VocabRef? Urgency,
    [property: Description("Open changes linked to the obligation, 0 or more.")] int OpenChangeCount);

[Description("How many rows each section holds.")]
public sealed record HomeWorkCounts(
    [property: Description("Overdue, 0 or more.")] int Overdue,
    [property: Description("Due within MY_WORK_DUE_SOON_DAYS, 0 or more.")] int DueSoon,
    [property: Description("Changed lately, 0 or more.")] int Aware,
    [property: Description("Everything else, 0 or more.")] int Open);

[Description("One page of My work.")]
public sealed record HomeWorkPage(
    [property: Description("mine or unit."), AllowedValues("mine", "unit")] string Scope,
    [property: Description("The department listed, or null.")] Guid? Unit,
    [property: Description("Rows per section.")] HomeWorkCounts Counts,
    [property: Description("Kinds left out because the reader's role cannot read them."), AllowedValues("change_case", "internal_item", "tenant_obligation")] IReadOnlyList<string> PermissionLimited,
    [property: Description("The rows on this page.")] IReadOnlyList<HomeWorkItem> Items,
    [property: Description("How many rows match, 0 or more.")] int Total);