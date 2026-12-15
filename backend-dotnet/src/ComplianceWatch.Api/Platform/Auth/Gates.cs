using ComplianceWatch.Platform.Http;

namespace ComplianceWatch.Platform.Auth;

/// <summary>Why a route has no permission or scope gate. Every /api route carries a gate or one of these (the route guard test reads them).</summary>
public enum UngatedReason
{
    /// <summary>Open to anyone: health and the sign-in start.</summary>
    Public,
    /// <summary>The sign-in itself.</summary>
    SignIn,
    /// <summary>Acts on the caller's own account or session only.</summary>
    Self,
    /// <summary>The gate is in the logic because one gate cannot express it; the description says how.</summary>
    InLogic,
}

public sealed record GateMetadata(string? Permission, string? Scope, bool StepUp, UngatedReason? Ungated, bool PersonOnly = false);

/// <summary>
/// The route gates (playbook 4.2): a permission for people, a scope for machines, and a step-up
/// for the sensitive actions. The 403 is structured: `code` and `requiredPermission`.
/// </summary>
public static class Gates
{
    /// <summary>A person holding <paramref name="permission"/>. A person's token may read but never write.</summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new GateMetadata(permission, null, false, null)).AddEndpointFilter(async (ctx, next) =>
        {
            var caller = Current(ctx.HttpContext);
            if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
            if (!caller.Has(permission))
                throw new ProblemException(403, "permission_denied", "Your role does not allow this.") { RequiredPermission = permission };
            if (caller.IsReadOnlyCredential && !IsRead(ctx.HttpContext))
                throw Problems.Of("read_only_credential", "This credential can read but never change anything.");
            return await next(ctx);
        });

    /// <summary>A machine principal holding <paramref name="scope"/>.</summary>
    public static TBuilder RequireScope<TBuilder>(this TBuilder builder, string scope) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new GateMetadata(null, scope, false, null)).AddEndpointFilter(async (ctx, next) =>
        {
            var caller = Current(ctx.HttpContext);
            if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "A valid token is required.");
            if (!caller.HasScope(scope))
                throw new ProblemException(403, "scope_missing", $"This credential does not hold the scope {scope}.") { RequiredPermission = scope };
            if (caller.AgentAccessId is not null && !IsRead(ctx.HttpContext))
                throw Problems.Of("read_only_credential", "This credential can read but never change anything.");
            return await next(ctx);
        });

    /// <summary>
    /// A fresh step-up (ID-06 as amended): Entra ID authenticated the person under the step-up
    /// authentication context within STEP_UP_FRESHNESS_MINUTES. Otherwise 403 step_up_required
    /// with the address that performs it. Only a browser session can step up.
    /// </summary>
    public static TBuilder RequireStepUp<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new GateMetadata(null, null, true, null)).AddEndpointFilter(async (ctx, next) =>
        {
            EnforceStepUp(ctx.HttpContext);
            return await next(ctx);
        });

    /// <summary>Where the step-up this request proved fresh is kept, for the audit row.</summary>
    public const string VerifiedStepUpItem = "cw.step_up_verified";

    /// <summary>For logic whose step-up depends on the caller kind (a person steps up, an agent does not).</summary>
    public static Guid EnforceStepUp(HttpContext http)
    {
        var caller = Current(http);
        var settings = http.RequestServices.GetRequiredService<Settings>();
        var clock = http.RequestServices.GetRequiredService<TimeProvider>();
        if (caller.Kind != CallerKind.Person || caller.StepUpEventId is null || caller.StepUpAt is null
            || clock.GetUtcNow() - caller.StepUpAt.Value > TimeSpan.FromMinutes(settings.StepUpFreshnessMinutes))
        {
            throw new ProblemException(403, "step_up_required", "Confirm this action by signing in again.")
            {
                StepUpUrl = "/api/v1/auth/step-up",
            };
        }
        http.Items[VerifiedStepUpItem] = caller.StepUpEventId.Value;
        return caller.StepUpEventId.Value;
    }

    public static TBuilder Ungated<TBuilder>(this TBuilder builder, UngatedReason reason) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new GateMetadata(null, null, false, reason));

    /// <summary>
    /// Signed in as a person, with no particular permission (for example the caller's own profile or My work).
    /// A person's token may read but never write, as under RequirePermission.
    /// </summary>
    public static TBuilder RequirePerson<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new GateMetadata(null, null, false, null, PersonOnly: true)).AddEndpointFilter(async (ctx, next) =>
        {
            var caller = Current(ctx.HttpContext);
            if (!caller.IsPerson) throw Problems.Of("unauthenticated", "Sign in to continue.");
            if (caller.IsReadOnlyCredential && !IsRead(ctx.HttpContext))
                throw Problems.Of("read_only_credential", "This credential can read but never change anything.");
            return await next(ctx);
        });

    private static Caller Current(HttpContext http) => http.Items[typeof(Caller)] as Caller ?? Caller.Anonymous;

    private static bool IsRead(HttpContext http) => HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method);
}
