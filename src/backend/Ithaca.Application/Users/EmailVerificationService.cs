using Ithaca.Application.Auth;
using Ithaca.Application.Common;
using Ithaca.Application.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ithaca.Application.Users;

/// <summary>
/// Soft email verification (api-contract.md §4): sends a 24-hour verification link on registration and on request, and
/// marks the account's email confirmed when the token is submitted. Sending is best-effort so a transient email outage
/// never blocks registration. Logs never carry the address or token.
/// </summary>
public sealed partial class EmailVerificationService(
    ISessionManager sessions,
    ICurrentActor current,
    IEmailSender email,
    IOptions<EmailOptions> options,
    ILogger<EmailVerificationService> logger)
{
    private const string Template = "verify-email";

    /// <summary>Sends a verification link if the user exists and is not yet verified. Never fails the caller.</summary>
    public async Task SendForUserAsync(Guid userId, CancellationToken ct)
    {
        var ticket = await sessions.CreateEmailVerificationAsync(userId, ct);
        if (ticket is null)
        {
            return;
        }

        var link = $"{options.Value.SiteUrl.TrimEnd('/')}/verify-email?token={Uri.EscapeDataString(ticket.Token)}";
        var message = EmailTemplates.Render(Template, ticket.Email, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["displayName"] = ticket.DisplayName,
            ["link"] = link,
            ["expiresIn"] = Describe(EmailVerificationTicket.Lifetime),
        });

        if (!await email.SendAsync(message, ct))
        {
            LogNotSent(logger);
        }
    }

    /// <summary>Sends a fresh verification link to the signed-in user when their email is not yet verified.</summary>
    public async Task<Result> ResendAsync(CancellationToken ct)
    {
        if (current.Actor is not { IsAccount: true } actor)
        {
            return AuthErrors.Unauthenticated;
        }

        await SendForUserAsync(actor.Id, ct);
        return Result.Success();
    }

    /// <summary>Marks the token's account verified (idempotent if already verified); <c>auth.invalid_verification_token</c> otherwise.</summary>
    public Task<Result> VerifyAsync(VerifyEmailRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return sessions.VerifyEmailAsync(request.Token, ct);
    }

    private static string Describe(TimeSpan span) => span.TotalMinutes % 60 == 0
        ? span.TotalHours == 1 ? "1 hour" : $"{span.TotalHours:0} hours"
        : $"{span.TotalMinutes:0} minutes";

    [LoggerMessage(Level = LogLevel.Warning, Message = "An email verification message could not be sent")]
    private static partial void LogNotSent(ILogger logger);
}
