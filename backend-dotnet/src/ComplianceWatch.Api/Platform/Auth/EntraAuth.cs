using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Platform.Audit;
using Google.Apis.Auth.OAuth2;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace ComplianceWatch.Platform.Auth;

/// <summary>
/// Authentication for the SEB edition (ADR 0072, ADR 0074):
/// - people sign in with Entra ID (OpenID Connect, authorisation code with PKCE) and get a
///   server-side session cookie; the API is its own backend-for-frontend, so no token ever
///   reaches the browser;
/// - a step-up is a fresh Entra ID authentication under the Conditional Access authentication
///   context STEP_UP_AUTH_CONTEXT, which SEB's policy ties to phishing-resistant MFA;
/// - machines present a token their own platform signed: a Google ID token (agents on Gemini
///   Enterprise Agent Platform) or an Entra ID access token (integrations, and people's tools).
/// There are no passwords, no API keys and no shared secrets in the app.
/// </summary>
public static class EntraAuth
{
    public const string Cookie = CookieAuthenticationDefaults.AuthenticationScheme;
    public const string Oidc = "entra";
    public const string GoogleBearer = "google";
    public const string EntraBearer = "entra-token";
    public const string Smart = "smart";
    public const string NoBearer = "no-bearer";
    public const string StepUpItem = "cw.step_up";

    public static IServiceCollection AddEntraAuth(this IServiceCollection services, Settings settings)
    {
        services.AddSingleton<SessionStore>();
        services.AddScoped<UserDirectory>();
        services.AddScoped<Caller>(sp => sp.GetRequiredService<IHttpContextAccessor>().HttpContext?.Items[typeof(Caller)] as Caller ?? Caller.Anonymous);

        var authority = settings.EntraAuthority;
        // Metadata and keys over plain http only from the E2E identity provider on this
        // machine; Entra ID's own authority is https, and nothing else can be set outside E2E.
        var requireHttps = authority.StartsWith("https://", StringComparison.Ordinal);
        var auth = services.AddAuthentication(o =>
        {
            o.DefaultScheme = Smart;
            o.DefaultChallengeScheme = Smart;
        });
        var entraBearer = settings.EntraTenantId.Length > 0 && settings.EntraApiAudience.Length > 0;
        var googleBearer = settings.MachineAudience.Length > 0;
        auth.AddPolicyScheme(Smart, "Session or token", o => o.ForwardDefaultSelector = http => SelectScheme(http, googleBearer, entraBearer));
        auth.AddScheme<AuthenticationSchemeOptions, NoBearerHandler>(NoBearer, _ => { });
        auth.AddCookie(Cookie, o => { });
        services.AddOptions<CookieAuthenticationOptions>(Cookie)
            .Configure<SessionStore>((o, store) => SessionCookie.Configure(o, settings, store));

        if (settings.EntraTenantId.Length > 0)
        {
            auth.AddOpenIdConnect(Oidc, o =>
            {
                o.SignInScheme = Cookie;
                o.Authority = authority;
                o.RequireHttpsMetadata = requireHttps;
                o.ClientId = settings.EntraClientId;
                o.ClientSecret = settings.EntraClientSecret.Length > 0 ? settings.EntraClientSecret : null;
                o.ResponseType = OpenIdConnectResponseType.Code;
                o.UsePkce = true;
                // The code comes back on a top-level GET, not a cross-site form post: the
                // same-origin write check would refuse a POST from Entra ID's origin, and the
                // SameSite=Lax session cookie a step-up completes against rides only on a GET.
                o.ResponseMode = OpenIdConnectResponseMode.Query;
                o.SaveTokens = false;
                o.MapInboundClaims = false;
                o.GetClaimsFromUserInfoEndpoint = false;
                o.CallbackPath = "/api/v1/auth/callback";
                o.SignedOutCallbackPath = "/api/v1/auth/signed-out";
                o.Scope.Clear();
                o.Scope.Add("openid");
                o.Scope.Add("profile");
                o.Scope.Add("email");
                o.TokenValidationParameters.ValidIssuer = authority;
                o.TokenValidationParameters.NameClaimType = "name";
                o.Events.OnRedirectToIdentityProvider = ctx =>
                {
                    if (ctx.Properties.Items.ContainsKey(StepUpItem))
                    {
                        // Ask for the authentication context and a fresh authentication.
                        var claims = JsonSerializer.Serialize(new { id_token = new { acrs = new { essential = true, value = settings.StepUpAuthContext } } });
                        ctx.ProtocolMessage.SetParameter("claims", claims);
                        ctx.ProtocolMessage.MaxAge = "0";
                        ctx.ProtocolMessage.Prompt = "login";
                    }
                    return Task.CompletedTask;
                };
                o.Events.OnAuthorizationCodeReceived = async ctx =>
                {
                    if (!settings.EntraFederatedCredential) return;
                    // Workload identity federation: the Cloud Run service account's Google ID
                    // token is the client assertion, so no client secret exists anywhere.
                    var credential = await GoogleCredential.GetApplicationDefaultAsync();
                    var oidc = await credential.GetOidcTokenAsync(OidcTokenOptions.FromTargetAudience("api://AzureADTokenExchange"));
                    ctx.TokenEndpointRequest!.ClientAssertionType = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";
                    ctx.TokenEndpointRequest.ClientAssertion = await oidc.GetAccessTokenAsync();
                };
                o.Events.OnTokenValidated = ctx => ctx.HttpContext.RequestServices.GetRequiredService<UserDirectory>().OnEntraSignIn(ctx);
                o.Events.OnRemoteFailure = ctx => OnRemoteFailure(ctx, settings);
            });

            if (entraBearer)
            {
                auth.AddJwtBearer(EntraBearer, o =>
                {
                    o.Authority = authority;
                    o.RequireHttpsMetadata = requireHttps;
                    o.MapInboundClaims = false;
                    o.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidIssuer = authority,
                        ValidAudiences = ApiAudiences(settings),
                    };
                });
            }
        }

        if (googleBearer)
        {
            auth.AddJwtBearer(GoogleBearer, o =>
            {
                o.Authority = "https://accounts.google.com";
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuers = ["https://accounts.google.com", "accounts.google.com"],
                    ValidAudience = settings.MachineAudience,
                };
            });
        }
        services.AddAuthorization();
        return services;
    }

    /// <summary>
    /// Entra ID or the person gave up or refused. A failed step-up goes back to the pop-up's own
    /// page, which tells the screen that asked; a failed sign-in goes back to the sign-in screen.
    /// </summary>
    internal static Task OnRemoteFailure(RemoteFailureContext ctx, Settings settings)
    {
        var stepUp = ctx.Properties?.Items.ContainsKey(StepUpItem) == true;
        // A sign-in that a page opened in a window of its own (a session that ended during a write)
        // reports there, so the page learns of the failure without the person closing the window.
        var window = ctx.Properties?.RedirectUri?.EndsWith("/step-up-done", StringComparison.Ordinal) == true;
        ctx.Response.Redirect(settings.AppBaseUrl + (stepUp ? "/step-up-done?error=step_up_failed" : window ? "/step-up-done?error=signin_failed" : "/sign-in?error=signin_failed"));
        ctx.HandleResponse();
        return Task.CompletedTask;
    }

    /// <summary>
    /// The audiences an Entra ID token for the API may name: the Application ID URI and, for
    /// the default `api://client-id` form, the client id inside it, which is what a v2.0 access
    /// token carries. The sign-in client's own id is not one of them unless it is that same id.
    /// </summary>
    internal static string[] ApiAudiences(Settings settings)
    {
        const string prefix = "api://";
        var audience = settings.EntraApiAudience;
        return audience.StartsWith(prefix, StringComparison.Ordinal) ? [audience, audience[prefix.Length..]] : [audience];
    }

    /// <summary>
    /// A bearer token goes to the scheme of its issuer; everything else is the session cookie.
    /// A token whose issuer is not set up here authenticates nobody, so the call answers 401.
    /// </summary>
    private static string SelectScheme(HttpContext http, bool googleBearer, bool entraBearer)
    {
        var header = http.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.Ordinal)) return Cookie;
        var google = UnverifiedIssuer(header["Bearer ".Length..]).Contains("accounts.google.com", StringComparison.Ordinal);
        return google ? (googleBearer ? GoogleBearer : NoBearer) : (entraBearer ? EntraBearer : NoBearer);
    }

    /// <summary>Reads `iss` to route the token. The chosen scheme then validates it in full.</summary>
    private static string UnverifiedIssuer(string jwt)
    {
        var parts = jwt.Split('.');
        if (parts.Length != 3) return "";
        try
        {
            using var doc = JsonDocument.Parse(Base64UrlEncoder.Decode(parts[1]));
            return doc.RootElement.TryGetProperty("iss", out var iss) ? iss.GetString() ?? "" : "";
        }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException)
        {
            return "";
        }
    }

    /// <summary>The sign-in, step-up, sign-out and session routes. Ungated by design: they are how a caller becomes a caller.</summary>
    public static void MapAuthEndpoints(this RouteGroupBuilder api, Settings settings)
    {
        var group = api.MapGroup("/auth").WithTags("Identity");

        group.MapGet("/sign-in", (string? returnTo) =>
                Results.Challenge(new AuthenticationProperties { RedirectUri = LocalPath(settings, returnTo) }, [Oidc]))
            .Ungated(UngatedReason.SignIn)
            .WithSummary("Sign in with Entra ID")
            .WithDescription("Starts the Entra ID sign-in and returns the browser to `returnTo`, a path in the app, afterwards.");

        group.MapGet("/step-up", (string? returnTo) =>
            {
                var props = new AuthenticationProperties { RedirectUri = LocalPath(settings, returnTo ?? "/step-up-done") };
                props.Items[StepUpItem] = "1";
                return Results.Challenge(props, [Oidc]);
            })
            .RequirePerson()
            .WithSummary("Confirm it is you")
            .WithDescription("Asks Entra ID to authenticate the signed-in person again under the step-up authentication context. A sensitive action then succeeds for STEP_UP_FRESHNESS_MINUTES.");

        group.MapPost("/sign-out", async (HttpContext http) =>
            {
                await http.SignOutAsync(Cookie);
                return Results.NoContent();
            })
            .Ungated(UngatedReason.Self)
            .WithSummary("Sign out")
            .WithDescription("Ends this browser session. The Entra ID session of the person is not touched.");

        group.MapGet("/sessions", (Caller caller, UserDirectory directory, CancellationToken ct) => directory.Sessions(caller, ct))
            .RequirePerson()
            .WithSummary("List your sessions")
            .WithDescription("The caller's own live browser sessions, newest first, with where and when each was last used.");

        group.MapDelete("/sessions/{id:guid}", (Guid id, Caller caller, Auditor auditor, HttpContext http, UserDirectory directory, CancellationToken ct) =>
                directory.Revoke(caller, auditor, http, id, ct))
            .RequirePerson()
            .WithSummary("End one of your sessions")
            .WithDescription("Revokes one of the caller's own sessions, with a security log row and an audit row. The next request from it answers 401. Errors: 404 `not_found` when the session is not the caller's or has already ended.");
    }

    /// <summary>Only a path inside the app: an open redirect would hand a phishing page our sign-in.</summary>
    private static string LocalPath(Settings settings, string? returnTo)
    {
        var path = returnTo is { Length: > 0 } && returnTo.StartsWith('/') && !returnTo.StartsWith("//", StringComparison.Ordinal) && !returnTo.Contains('\\')
            ? returnTo
            : "/";
        return settings.AppBaseUrl + path;
    }
}

/// <summary>Where a bearer token goes when no scheme is set up for its issuer: it names nobody.</summary>
internal sealed class NoBearerHandler(Microsoft.Extensions.Options.IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, System.Text.Encodings.Web.UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
}
