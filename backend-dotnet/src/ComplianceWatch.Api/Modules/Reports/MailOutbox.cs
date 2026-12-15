using System.ComponentModel;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;

namespace ComplianceWatch.Modules.Reports;

[Description("One message the stand-in mailer sent.")]
public sealed record MailOutboxMessage(
    [property: Description("The address it went to.")] string To,
    [property: Description("Its subject.")] string Subject,
    [property: Description("Its plain-text body.")] string Body);

/// <summary>
/// The stand-in mailer's outbox for end-to-end journeys (COL-S1 reads it). It answers 404
/// unless E2E_MODE is on with the stand-in mailer, and production refuses to boot with that mode.
/// </summary>
public sealed class MailOutboxModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        api.MapGet("/e2e/mail-outbox", (Settings settings, IMailer mailer) =>
            {
                if (!settings.E2EMode || mailer is not MockMailer mock) throw Problems.NotFound();
                lock (mock.Sent) return mock.Sent.Select(m => new MailOutboxMessage(m.To, m.Subject, m.TextBody)).ToList();
            })
            .Ungated(UngatedReason.Public)
            .WithTags("Shared")
            .WithName("e2eMailOutbox")
            .WithSummary("Read the mail a test run sent (test environments only)")
            .WithDescription("For automated end-to-end runs only: every message the stand-in mailer holds, oldest first, unpaged. No credential is needed: the test mode is the whole gate. It changes nothing. Errors: `not_found` (404) whenever end-to-end test mode or the stand-in mailer is off, which is always the case when deployed.");
    }
}
