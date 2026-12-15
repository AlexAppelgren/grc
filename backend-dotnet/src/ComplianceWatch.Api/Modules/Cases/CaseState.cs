using ComplianceWatch.Platform.Http;

namespace ComplianceWatch.Modules.Cases;

/// <summary>The seven fixed categories of a case (CLAUDE.md section 5). A sub-status is a vocabulary row inside one and never a state.</summary>
public static class Category
{
    public const string New = "new";
    public const string Assigned = "assigned";
    public const string Assessing = "assessing";
    public const string Implementing = "implementing";
    public const string Signoff = "signoff";
    public const string Closed = "closed";
    public const string Dismissed = "dismissed";

    public static bool IsOpen(string category) => category is not (Closed or Dismissed);
}

/// <summary>The fixed kinds of the close_reason list.</summary>
public static class CloseKind
{
    public const string SignedOff = "signed_off";
    public const string NoAction = "no_action";
    public const string NotApplicable = "not_applicable";
}

/// <summary>
/// What the guards read about a case, the move and the person making it, built fresh for every
/// read and move. Fields a move supplies (owner, reason) are read only by <see cref="CaseState.Check"/>.
/// </summary>
public sealed record CaseFacts(
    bool OwnerSet,
    bool ReasonGiven,
    bool WhySaved,
    int OpenActionCount,
    int CleanEvidenceCount,
    Guid? SignoffRequester,
    Guid? Actor,
    string? CloseReasonKind);

/// <summary>
/// The case state machine (CAS-02, CAS-06, CAS-08). Pure: it decides every move from the fixed
/// categories and a <see cref="CaseFacts"/>. <see cref="Allowed"/> feeds allowedTransitions and
/// every move passes <see cref="Check"/> first. No other file holds a transition table.
/// </summary>
public static class CaseState
{
    private sealed record Guard(string Code, Func<CaseFacts, bool> Holds, bool OnRequest = false);

    private static readonly Dictionary<string, string[]> Transitions = new()
    {
        [Category.New] = [Category.Assigned, Category.Dismissed],
        [Category.Dismissed] = [Category.New],
        [Category.Assigned] = [Category.Assessing, Category.Closed],
        [Category.Assessing] = [Category.Implementing, Category.Closed],
        [Category.Implementing] = [Category.Signoff],
        [Category.Signoff] = [Category.Implementing, Category.Closed],
        // Only a one-person close reopens; a signed-off close stays final (the guard below).
        [Category.Closed] = [Category.New],
    };

    /// <summary>The close reasons one person may choose. Anything else needs the sign-off route and a second person.</summary>
    public static readonly IReadOnlySet<string> OnePersonClose = new HashSet<string> { CloseKind.NoAction, CloseKind.NotApplicable };

    private static readonly Guard[] OnePersonCloseGuards =
    [
        new("reason_required", f => f.CloseReasonKind is not null, OnRequest: true),
        new("four_eyes_violation", f => f.CloseReasonKind is not null && OnePersonClose.Contains(f.CloseReasonKind), OnRequest: true),
    ];

    private static readonly Dictionary<(string, string), Guard[]> Guards = new()
    {
        [(Category.New, Category.Assigned)] = [new("owner_required", f => f.OwnerSet, OnRequest: true)],
        [(Category.New, Category.Dismissed)] = [new("reason_required", f => f.ReasonGiven, OnRequest: true)],
        [(Category.Assigned, Category.Closed)] = OnePersonCloseGuards,
        [(Category.Assessing, Category.Implementing)] = [new("why_required", f => f.WhySaved)],
        [(Category.Assessing, Category.Closed)] = OnePersonCloseGuards,
        [(Category.Implementing, Category.Signoff)] =
        [
            new("open_actions", f => f.OpenActionCount == 0),
            new("evidence_missing", f => f.CleanEvidenceCount >= 1),
        ],
        [(Category.Signoff, Category.Closed)] =
        [
            new("four_eyes_violation", f => f.SignoffRequester is not null && f.Actor is not null && f.Actor != f.SignoffRequester),
        ],
        [(Category.Closed, Category.New)] =
        [
            new("invalid_transition", f => f.CloseReasonKind is not null && OnePersonClose.Contains(f.CloseReasonKind)),
        ],
    };

    private static readonly Dictionary<string, string> Detail = new()
    {
        ["invalid_transition"] = "This case cannot move there from where it is now.",
        ["owner_required"] = "Choose an owner to triage the case.",
        ["reason_required"] = "Choose a reason.",
        ["why_required"] = "Save why the change matters before starting the work.",
        ["open_actions"] = "Every action must be done before sign-off can be requested.",
        ["evidence_missing"] = "Attach at least one piece of evidence before requesting sign-off.",
        ["four_eyes_violation"] = "A second person must sign off.",
    };

    /// <summary>A refused move, carrying invalid_transition or the failing guard's own code (409 or 422 by the code's status).</summary>
    public static ProblemException Refusal(string code) => Problems.Of(code, Detail[code]);

    /// <summary>Throws the refusal unless the move is drawn and every guard on it holds.</summary>
    public static void Check(string from, string to, CaseFacts facts)
    {
        if (!Transitions[from].Contains(to)) throw Refusal("invalid_transition");
        foreach (var guard in Guards.GetValueOrDefault((from, to), []))
            if (!guard.Holds(facts)) throw Refusal(guard.Code);
    }

    /// <summary>
    /// The categories a case may move to from <paramref name="category"/>. Guards on what the
    /// move supplies are left to <see cref="Check"/>, so a new case lists triage before it has an owner.
    /// </summary>
    public static IReadOnlyList<string> Allowed(string category, CaseFacts facts) =>
        Transitions[category]
            .Where(to => Guards.GetValueOrDefault((category, to), []).All(g => g.OnRequest || g.Holds(facts)))
            .ToList();
}
