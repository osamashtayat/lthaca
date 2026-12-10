using Ithaca.Application.Common;
using Ithaca.Application.Imports;
using Ithaca.Application.Rooms;
using Ithaca.Domain.Imports;
using Ithaca.Domain.Taste;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Auth;

/// <summary>
/// Anonymous upgrade (ADR-0039, api-contract.md §4): when an anonymous user registers, signs in or resets a password,
/// everything it owns moves to the account. Library rows merge by the import rule (never remove; the account wins), taste
/// dismissals are added, solo decks, mood picks and imports move as they are (an active import gives way to the account's
/// own), and room memberships move like a guest's (<see cref="GuestUpgrade.MoveMemberAsync"/>). The anonymous user is then
/// marked merged; <see cref="AnonymousService.PurgeAsync"/> runs the same move again before deleting it, so rows written
/// meanwhile (an import batch already running) still reach the account. A collaborator of <see cref="SignInCompletion"/>
/// and <see cref="AnonymousService"/>.
/// </summary>
public sealed class AnonymousUpgrade(IAppDbContext db, ISessionManager sessions, GuestUpgrade rooms, TimeProvider time)
{
    /// <param name="previous">The caller as it was before the session switched to the account.</param>
    public async Task ApplyAsync(Actor? previous, Guid accountId, CancellationToken ct)
    {
        if (previous is not { IsAnonymous: true } || previous.Id == accountId)
        {
            return;
        }

        await MoveAsync(previous.Id, accountId, markMerged: true, ct);
    }

    /// <summary>Moves what <paramref name="from"/> owns to <paramref name="to"/>. Idempotent: a second run moves only what's new.</summary>
    public async Task MoveAsync(Guid from, Guid to, bool markMerged, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        await StageLibraryAsync(from, to, now, ct);
        await StageDismissalsAsync(from, to, ct);

        foreach (var deck in await db.Decks.Where(d => d.UserId == from).ToListAsync(ct))
        {
            deck.TransferToUser(to);
        }

        foreach (var mood in await db.MoodQueries.Where(m => m.UserId == from).ToListAsync(ct))
        {
            mood.TransferToUser(to);
        }

        var (movedImports, stoppedImports) = await StageImportsAsync(from, to, now, ct);
        if (markMerged)
        {
            await sessions.StageMergedAsync(from, to, ct);
        }

        await db.SaveChangesAsync(ct);
        if (stoppedImports.Count > 0)
        {
            await db.ImportItems
                .Where(i => stoppedImports.Contains(i.ImportJobId) && i.NotFoundReason == null)
                .ExecuteDeleteAsync(ct);
        }

        if (movedImports)
        {
            // Job rule 6 across both histories: only the account's latest import keeps its not-found list.
            var latest = await db.ImportJobs.Where(j => j.UserId == to)
                .OrderByDescending(j => j.CreatedAt).ThenByDescending(j => j.Id).Select(j => j.Id).FirstAsync(ct);
            await ImportNotFoundLists.KeepOnlyAsync(db, to, latest, ct);
        }

        await MoveRoomMembershipsAsync(from, to, now, ct);
    }

    private async Task StageLibraryAsync(Guid from, Guid to, DateTimeOffset now, CancellationToken ct)
    {
        var theirs = await db.UserFilms.Where(u => u.UserId == from).ToListAsync(ct);
        if (theirs.Count == 0)
        {
            return;
        }

        var filmIds = theirs.Select(u => u.FilmId).ToList();
        var mine = await db.UserFilms.Where(u => u.UserId == to && filmIds.Contains(u.FilmId)).ToDictionaryAsync(u => u.FilmId, ct);
        foreach (var film in theirs)
        {
            if (mine.TryGetValue(film.FilmId, out var existing))
            {
                existing.MergeImport(film.Seen, film.Liked, film.OnWatchlist, film.RatingHalfStars, now);
            }
            else
            {
                db.UserFilms.Add(film.CopyFor(to));
            }

            db.UserFilms.Remove(film);
        }
    }

    private async Task StageDismissalsAsync(Guid from, Guid to, CancellationToken ct)
    {
        var theirs = await db.TasteDismissals.Where(d => d.UserId == from).ToListAsync(ct);
        if (theirs.Count == 0)
        {
            return;
        }

        var filmIds = theirs.Select(d => d.FilmId).ToList();
        var mine = await db.TasteDismissals.Where(d => d.UserId == to && filmIds.Contains(d.FilmId)).Select(d => d.FilmId).ToListAsync(ct);
        foreach (var dismissal in theirs)
        {
            if (!mine.Contains(dismissal.FilmId))
            {
                db.TasteDismissals.Add(TasteDismissal.Create(to, dismissal.FilmId, dismissal.CreatedAt));
            }

            db.TasteDismissals.Remove(dismissal);
        }
    }

    /// <summary>Moves every import; an active one stops when the account already has an active import (one per user).</summary>
    private async Task<(bool Moved, List<Guid> Stopped)> StageImportsAsync(Guid from, Guid to, DateTimeOffset now, CancellationToken ct)
    {
        var jobs = await db.ImportJobs.Where(j => j.UserId == from).ToListAsync(ct);
        var stopped = new List<Guid>();
        if (jobs.Count == 0)
        {
            return (false, stopped);
        }

        var accountHasActive = await db.ImportJobs.AnyAsync(
            j => j.UserId == to && (j.Status == ImportStatus.Queued || j.Status == ImportStatus.Running), ct);
        foreach (var job in jobs)
        {
            if (job.IsActive && accountHasActive)
            {
                job.Stop(now);
                stopped.Add(job.Id);
            }
            else if (job.IsActive)
            {
                accountHasActive = true;
            }

            job.TransferToUser(to);
        }

        return (true, stopped);
    }

    private async Task MoveRoomMembershipsAsync(Guid from, Guid to, DateTimeOffset now, CancellationToken ct)
    {
        var memberships = await db.RoomMembers.Where(m => m.UserId == from).ToListAsync(ct);
        foreach (var member in memberships)
        {
            if (member.IsPresent)
            {
                await rooms.MoveMemberAsync(member, to, now, ct);
            }
            else if (!await db.RoomMembers.AnyAsync(m => m.RoomId == member.RoomId && m.UserId == to, ct))
            {
                // A room they left: their votes still count in its history, so the row moves too.
                member.TransferToUser(to);
                await db.SaveChangesAsync(ct);
            }
        }
    }
}
