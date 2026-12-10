using Microsoft.AspNetCore.Identity;

namespace Ithaca.Infrastructure.Identity;

/// <summary>
/// A registered <c>User</c>: the Identity account plus our profile fields. Lives in Infrastructure so Domain and
/// Application never see Identity types; they read it as <c>UserReadModel</c> through <c>IAppDbContext.Users</c>.
/// <see cref="IdentityUser{TKey}.UserName"/> is the id (sign-in is by email), so any valid email can register.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// An anonymous user (ADR-0039): no email, no password, made for a visitor's first solo action. Everything it owns
    /// moves to an account on register or sign-in; the purge deletes it after <c>AnonymousUsers.IdleLifetime</c>.
    /// </summary>
    public bool IsAnonymous { get; set; }

    /// <summary>Anonymous users only: the account it was moved to on sign-in; the purge deletes it shortly after.</summary>
    public Guid? MergedInto { get; set; }

    /// <summary>Anonymous users only: when it was last seen, touched at most once a day; the purge reads it.</summary>
    public DateTimeOffset? LastSeenAt { get; set; }
}
