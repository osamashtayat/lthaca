namespace Ithaca.Application.Users;

/// <summary>
/// A registered <c>User</c> as services read it. The account itself (credentials, lockout) is ASP.NET Core Identity's and
/// lives in Infrastructure, so Domain and Application never see Identity types; <c>IAppDbContext.Users</c> projects to this.
/// Init properties, not a constructor: EF can translate filters on a member-initialised projection, not on a constructed one.
/// </summary>
public sealed record UserReadModel
{
    public required Guid Id { get; init; }

    public required string Email { get; init; }

    public required string DisplayName { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required bool EmailConfirmed { get; init; }

    /// <summary>An anonymous user (ADR-0039): <see cref="Email"/> is empty.</summary>
    public required bool IsAnonymous { get; init; }

    /// <summary>Anonymous users only: the account it moved to on sign-in.</summary>
    public required Guid? MergedInto { get; init; }

    /// <summary>Anonymous users only: last seen (touched at most once a day).</summary>
    public required DateTimeOffset? LastSeenAt { get; init; }
}
