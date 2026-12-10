using Ithaca.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Auth;

/// <summary>
/// Anonymous users (ADR-0039, api-contract.md §4): a visitor gets a <c>User</c> with no email or password, so every solo
/// feature works without signing in; signing in later moves it all to the account (<see cref="AnonymousUpgrade"/>).
/// </summary>
public sealed class AnonymousService(
    ISessionManager sessions,
    ICurrentActor current,
    IAppDbContext db,
    SignInCompletion completion,
    AnonymousUpgrade upgrade,
    TimeProvider time)
{
    /// <summary>The most anonymous users one purge round deletes; the next round takes the rest.</summary>
    public const int PurgeBatchSize = 500;

    /// <summary>
    /// Signs the caller in as a new anonymous user when there is no session; a user or anonymous user gets their own
    /// <see cref="CurrentUserDto"/> back and nothing is created; a room guest gets <see cref="AuthErrors.GuestSession"/>.
    /// </summary>
    public async Task<Result<CurrentUserDto>> CreateAsync(CancellationToken ct)
    {
        switch (current.Actor)
        {
            case { IsGuest: true }:
                return AuthErrors.GuestSession;
            case { IsUser: true } actor:
                return await completion.LoadUserAsync(actor.Id, ct);
        }

        var id = await sessions.SignInAnonymousAsync(ct);
        return await completion.LoadUserAsync(id, ct);
    }

    /// <summary>Notes that an anonymous caller was here (at most one write a day), so the purge keeps it.</summary>
    public Task TouchAsync(CancellationToken ct) =>
        current.Actor is { IsAnonymous: true } actor ? sessions.TouchAnonymousAsync(actor.Id, ct) : Task.CompletedTask;

    /// <summary>
    /// One purge round (the purge job calls it): anonymous users idle past their session (<see cref="AnonymousUsers.IdleLifetime"/>
    /// plus the <see cref="AnonymousUsers.TouchInterval"/> their last-seen time can lag) are deleted first; then those moved to
    /// an account more than <see cref="AnonymousUsers.MergedLifetime"/> ago get a last sweep into it and are deleted. Everything
    /// they still own goes with them (FK cascade). Idle users go first so a sweep that fails can't hold them back. Returns
    /// how many were deleted.
    /// </summary>
    public async Task<int> PurgeAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var mergedBefore = now - AnonymousUsers.MergedLifetime;
        var idleBefore = now - AnonymousUsers.IdleLifetime - AnonymousUsers.TouchInterval;

        var idle = await db.Users
            .Where(u => u.IsAnonymous && u.MergedInto == null && u.LastSeenAt < idleBefore)
            .OrderBy(u => u.Id)
            .Select(u => u.Id)
            .Take(PurgeBatchSize)
            .ToListAsync(ct);
        var deleted = idle.Count == 0 ? 0 : await sessions.DeleteAnonymousUsersAsync(idle, ct);

        var merged = await db.Users
            .Where(u => u.IsAnonymous && u.MergedInto != null && u.LastSeenAt < mergedBefore)
            .OrderBy(u => u.Id)
            .Select(u => new { u.Id, Into = u.MergedInto!.Value })
            .Take(PurgeBatchSize)
            .ToListAsync(ct);
        foreach (var user in merged)
        {
            if (await db.Users.AnyAsync(u => u.Id == user.Into && !u.IsAnonymous, ct))
            {
                await upgrade.MoveAsync(user.Id, user.Into, markMerged: false, ct);
            }
        }

        return deleted + (merged.Count == 0 ? 0 : await sessions.DeleteAnonymousUsersAsync([.. merged.Select(u => u.Id)], ct));
    }
}
