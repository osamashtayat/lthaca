namespace Ithaca.Application.Auth;

/// <summary>How long anonymous users live (ADR-0039, api-contract.md §4); one home for the numbers.</summary>
public static class AnonymousUsers
{
    /// <summary>
    /// The session cookie's sliding lifetime (ADR-0023; <c>AuthSetup.SessionLifetime</c> is this): an anonymous user not
    /// seen for longer can't be reached any more, so the purge deletes it with everything it owns.
    /// </summary>
    public static readonly TimeSpan IdleLifetime = TimeSpan.FromDays(30);

    /// <summary>Moved to an account → deleted this long after, once the purge has swept anything written meanwhile.</summary>
    public static readonly TimeSpan MergedLifetime = TimeSpan.FromHours(1);

    /// <summary><c>LastSeenAt</c> is written at most this often per anonymous user.</summary>
    public static readonly TimeSpan TouchInterval = TimeSpan.FromDays(1);
}
