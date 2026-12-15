using ComplianceWatch.Platform.Audit;

namespace ComplianceWatch.Platform.Auth;

/// <summary>Tier-one kind: who is calling. Routes and gates branch on it.</summary>
public enum CallerKind
{
    Anonymous,
    /// <summary>A person signed in through Entra ID with a browser session.</summary>
    Person,
    /// <summary>A person's Entra ID access token from a tool such as an MCP client. Reads only, never steps up (ACC-03 as amended).</summary>
    PersonToken,
    /// <summary>A workload: an agent on Agent Platform, an agent access entry's workload or an integration (ADR 0074).</summary>
    Machine,
}

/// <summary>
/// The caller of this request, loaded once per request by <see cref="CallerLoader"/>.
/// Permissions are the union of the person's roles; scopes are the machine principal's.
/// </summary>
public sealed class Caller
{
    public CallerKind Kind { get; init; }
    public Guid? UserId { get; init; }
    public Guid? SessionId { get; init; }
    public Guid? MachineId { get; init; }
    public Guid? AgentId { get; init; }
    public Guid? AgentAccessId { get; init; }
    /// <summary>A person's name or an agent's name: allowed in logs and the audit trail, never tenant content.</summary>
    public string Label { get; init; } = "";
    public IReadOnlySet<string> Permissions { get; init; } = new HashSet<string>();
    public IReadOnlySet<string> Scopes { get; init; } = new HashSet<string>();
    public Guid? StepUpEventId { get; init; }
    public DateTimeOffset? StepUpAt { get; init; }

    public static Caller Anonymous { get; } = new() { Kind = CallerKind.Anonymous };

    public bool IsPerson => Kind is CallerKind.Person or CallerKind.PersonToken;
    public bool IsReadOnlyCredential => Kind == CallerKind.PersonToken || AgentAccessId is not null;

    public bool Has(string permission) => IsPerson && Permissions.Contains(permission);
    public bool HasScope(string scope) => Kind == CallerKind.Machine && Scopes.Contains(scope);

    public Actor Actor => Kind switch
    {
        CallerKind.Person or CallerKind.PersonToken => new Actor(ActorType.User, UserId, Label),
        CallerKind.Machine => new Actor(ActorType.Agent, AgentAccessId ?? AgentId ?? MachineId, Label),
        _ => Actor.System(),
    };

    public Guid RequireUserId() => UserId ?? throw new InvalidOperationException("This route needs a person");
}
