using Ithaca.Application.Common;

namespace Ithaca.Application.Auth;

/// <summary>
/// Port to the account and session-cookie machinery (ASP.NET Core Identity, ADR-0012), implemented in Infrastructure.
/// Every method that changes the caller also switches the current request's principal, so a token issued later in the
/// same request (antiforgery) belongs to the new caller.
/// </summary>
public interface ISessionManager
{
    /// <summary>Creates the account and signs it in. <c>auth.email_taken</c> or a <c>validation</c> error on failure.</summary>
    Task<Result<Guid>> RegisterAsync(string email, string password, string displayName, CancellationToken ct);

    /// <summary>
    /// Checks the password with lockout and signs in. Every failure (unknown email, wrong password, locked out) is the
    /// same <c>auth.invalid_credentials</c>, so the answer never reveals which.
    /// </summary>
    Task<Result<Guid>> PasswordSignInAsync(string email, string password, CancellationToken ct);

    /// <summary>
    /// Creates an anonymous user (ADR-0039: no email, no password, <c>LastSeenAt</c> now) and signs it in with the normal
    /// persistent session. Returns its id.
    /// </summary>
    Task<Guid> SignInAnonymousAsync(CancellationToken ct);

    /// <summary>Sets an anonymous user's <c>LastSeenAt</c> to now when it is older than a day (one cheap update at most).</summary>
    Task TouchAnonymousAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Stages, in the shared unit of work, that this anonymous user moved to <paramref name="accountId"/> (ADR-0039):
    /// <c>MergedInto</c> set, <c>LastSeenAt</c> now (the purge deletes it an hour later) and a new security stamp, so any
    /// other session of it ends. False when it is gone.
    /// </summary>
    Task<bool> StageMergedAsync(Guid anonymousUserId, Guid accountId, CancellationToken ct);

    /// <summary>
    /// Stages an anonymous user's display name (the name it joins a room with, ADR-0039) in the shared unit of work; the
    /// caller's save commits it. False when it is gone or not anonymous.
    /// </summary>
    Task<bool> StageDisplayNameAsync(Guid anonymousUserId, string displayName, CancellationToken ct);

    /// <summary>Deletes these users if they are anonymous (never an account), with everything they own (FK cascade).</summary>
    Task<int> DeleteAnonymousUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);

    /// <summary>Issues a guest session valid for one room (ADR-0012). Called by room join (BE-10).</summary>
    Task SignInGuestAsync(Guid guestId, Guid roomId, string roomCode);

    /// <summary>Clears the session cookie (user or guest). Idempotent.</summary>
    Task SignOutAsync();

    /// <summary>Sets a user's display name (already trimmed and checked). False only when the account is gone.</summary>
    Task<bool> SetDisplayNameAsync(Guid userId, string displayName, CancellationToken ct);

    /// <summary>
    /// Re-authentication (api-contract.md §14): checks a signed-in user's password with the sign-in lockout, so a wrong one
    /// counts toward it. False when wrong, locked out or the account is gone, never saying which. A failure is saved at once,
    /// so call this before staging other changes.
    /// </summary>
    Task<bool> CheckPasswordAsync(Guid userId, string password, CancellationToken ct);

    /// <summary>
    /// Sets the user's new password (after <see cref="CheckPasswordAsync"/>). The security stamp changes, so the user's other
    /// sessions end; this one is re-issued and stays signed in. A <c>validation</c> error on <c>newPassword</c> on failure.
    /// </summary>
    Task<Result> ChangePasswordAsync(Guid userId, string newPassword, CancellationToken ct);

    /// <summary>
    /// Marks the account deleted in the shared unit of work: the caller's next <see cref="IAppDbContext.SaveChangesAsync"/>
    /// removes it, and with it (FK cascade) everything it owns. False when the account is already gone.
    /// </summary>
    Task<bool> StageAccountDeletionAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// A password reset link token for the account with this email (api-contract.md §4), or null when there is none. The
    /// token is valid for <see cref="PasswordResetTicket.Lifetime"/> and until the password changes (any change, a reset
    /// included, invalidates every outstanding token), so it works once.
    /// </summary>
    Task<PasswordResetTicket?> CreatePasswordResetAsync(string email, CancellationToken ct);

    /// <summary>
    /// Resets the password with a token from <see cref="CreatePasswordResetAsync"/>: sets the new password, lifts a sign-in
    /// lockout, ends the user's other sessions (new security stamp) and signs this caller in as the user.
    /// <c>auth.invalid_reset_token</c> (malformed, unknown, expired or used: never which) or a <c>validation</c> error on
    /// <c>newPassword</c>, with nothing changed.
    /// </summary>
    Task<Result<Guid>> ResetPasswordAsync(string token, string newPassword, CancellationToken ct);

    /// <summary>
    /// An email verification link token for the user (api-contract.md §4), or null when the user is gone or already
    /// verified. Valid for <see cref="EmailVerificationTicket.Lifetime"/> and while the account's email matches.
    /// </summary>
    Task<EmailVerificationTicket?> CreateEmailVerificationAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Marks the token's account verified (idempotent if already verified). Returns <c>auth.invalid_verification_token</c>
    /// when the token is malformed, unknown, expired or mismatched.
    /// </summary>
    Task<Result> VerifyEmailAsync(string token, CancellationToken ct);
}

/// <summary>Who a reset link goes to and the opaque token it carries.</summary>
public sealed record PasswordResetTicket(string Token, string Email, string DisplayName)
{
    /// <summary>How long a link works (owner, 2026-11-16).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);
}

/// <summary>Who a verification link goes to and the opaque token it carries.</summary>
public sealed record EmailVerificationTicket(string Token, string Email, string DisplayName)
{
    /// <summary>How long a verification link works.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
}
