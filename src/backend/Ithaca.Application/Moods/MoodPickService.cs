using System.Text.Json;
using Ithaca.Application.Ai;
using Ithaca.Application.Auth;
using Ithaca.Application.Common;
using Ithaca.Application.Decks;
using Ithaca.Application.Films;
using Ithaca.Application.Taste;
using Ithaca.Domain.Library;
using Ithaca.Domain.Moods;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Moods;

/// <summary>
/// By mood as 3 picks with a "why", refined by talking back (ADR-0038, api-contract.md §15), for the signed-in user from
/// <see cref="ICurrentActor"/>; another user's session is <c>mood.not_found</c>. A session is a <see cref="MoodQuery"/> with
/// its <see cref="MoodTurn"/>s. Each turn: the <see cref="MoodCandidateFinder"/> retrieves candidates from our catalog, the
/// AI picks <see cref="MoodTurn.MaxPicks"/> of them with a reason (<see cref="PickAdvisor"/>, ids validated); without the
/// AI the first candidates are the picks, with no reasons. Refine words pass the ADR-0022 guard
/// (<see cref="MoodInterpreter.ReadAsync"/>): a mood narrows the filters, anything else is ignored, never refused.
/// </summary>
public sealed class MoodPickService(
    IAppDbContext db,
    ICurrentActor current,
    MoodInterpreter interpreter,
    MoodCandidateFinder finder,
    PickAdvisor advisor,
    TasteProfileReader tastes,
    TimeProvider time)
{
    /// <summary>Most recently changed library rows read for the taste the AI sees.</summary>
    private const int LibraryTasteLimit = 200;

    /// <summary>"Shorter" never goes below this many minutes.</summary>
    private const int ShortestRuntime = 80;

    /// <summary>"Shorter" takes this much off the current limit (or off 2 hours without one).</summary>
    private const int ShorterBy = 20;

    /// <summary>"Older" / "newer": this many years away from the middle year of the films shown.</summary>
    private const int YearsAway = 5;

    /// <summary>What each chip means in words, for the search embedding only (the AI gets the chip names).</summary>
    private static readonly Dictionary<Mood, string> ChipWords = new()
    {
        [Mood.Cozy] = "cozy, warm and comforting",
        [Mood.Laugh] = "funny, something to laugh at",
        [Mood.KeepGuessing] = "twisty and suspenseful, keeps me guessing",
        [Mood.MakeMeFeel] = "moving and emotional",
        [Mood.TakeMeAway] = "escapist, takes me to another world",
        [Mood.Surprise] = "",
    };

    /// <summary>What a nudge means in words, for the search embedding; the others change filters or exclusions only.</summary>
    private static readonly Dictionary<MoodNudge, string> NudgeWords = new()
    {
        [MoodNudge.Lighter] = "lighter, more upbeat and fun",
        [MoodNudge.Darker] = "darker, more intense and serious",
    };

    public async Task<Result<MoodPicksDto>> CreateAsync(MoodInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (UserId() is not { } userId)
        {
            return AuthErrors.Unauthenticated;
        }

        var interpreted = await interpreter.InterpretAsync(userId, input, ct);
        if (!interpreted.IsSuccess)
        {
            return interpreted.Error; // nothing is created (ADR-0022)
        }

        var mood = interpreted.Value;
        db.MoodQueries.Add(mood);
        var turn = await NextTurnAsync(mood, userId, [], nudge: null, words: null, feedbackIgnored: false, ct);
        db.MoodTurns.Add(turn);
        await db.SaveChangesAsync(ct);
        return await DtoAsync(mood, [turn], ct);
    }

    public async Task<Result<MoodPicksDto>> GetAsync(Guid moodId, CancellationToken ct)
    {
        if (UserId() is not { } userId)
        {
            return AuthErrors.Unauthenticated;
        }

        return await LoadAsync(moodId, userId, ct) is { } session ? await DtoAsync(session.Mood, session.Turns, ct) : MoodErrors.NotFound;
    }

    public async Task<Result<MoodPicksDto>> RefineAsync(Guid moodId, RefineMoodRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Nudge is null && string.IsNullOrWhiteSpace(request.Text))
        {
            return MoodErrors.NudgeOrTextRequired;
        }

        if (UserId() is not { } userId)
        {
            return AuthErrors.Unauthenticated;
        }

        if (await LoadAsync(moodId, userId, ct) is not { } session)
        {
            return MoodErrors.NotFound;
        }

        var (mood, turns) = session;
        if (turns.Count >= MoodTurn.MaxTurns)
        {
            return MoodErrors.RefineLimit;
        }

        string? words = null;
        var feedbackIgnored = false;
        if (!string.IsNullOrWhiteSpace(request.Text))
        {
            var reading = await interpreter.ReadAsync(request.Text, ct);
            if (reading.IsSuccess)
            {
                var r = reading.Value;
                mood.Narrow(r.ExcludeGenres, r.MaxRuntimeMinutes, r.MinReleaseYear, r.MaxReleaseYear);
                words = request.Text.Trim();
            }
            else
            {
                feedbackIgnored = true; // not a mood, or unreadable right now: the nudge (or "different") still applies
            }
        }

        await ApplyNudgeAsync(mood, request.Nudge, turns[^1], userId, ct);
        var turn = await NextTurnAsync(mood, userId, turns, request.Nudge, words, feedbackIgnored, ct);
        db.MoodTurns.Add(turn);
        await db.SaveChangesAsync(ct);
        return await DtoAsync(mood, [.. turns, turn], ct);
    }

    /// <summary>The next turn's picks, not saved: candidates that weren't shown before, the AI's choice, padded in our order.</summary>
    private async Task<MoodTurn> NextTurnAsync(
        MoodQuery mood, Guid userId, List<MoodTurn> previous, MoodNudge? nudge, string? words, bool feedbackIgnored, CancellationToken ct)
    {
        var shown = previous.SelectMany(t => t.FilmIds).ToList();
        var taste = await tastes.ProfileAsync(userId, ct);
        var description = Describe(mood, previous.Select(t => (t.Nudge, t.FeedbackText)).Append((nudge, words)));
        var candidates = await finder.FindAsync(mood, userId, description, taste, shown, ct);

        var facts = await advisor.FactsAsync(candidates.Select(c => c.TmdbId), ct);
        var shownTmdb = await db.Films.AsNoTracking().Where(f => shown.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.TmdbId, ct);
        var input = new MoodPickInput(
            new MoodAsked(mood.TextIgnored ? null : mood.Text, mood.Moods.Select(m => JsonNamingPolicy.CamelCase.ConvertName(m.ToString())).ToList(), mood.MaxRuntimeMinutes),
            await PickTasteAsync(userId, ct),
            previous.Select((t, i) => new MoodPickTurn(
                t.FilmIds.Select(id => shownTmdb.GetValueOrDefault(id)).Where(id => id != 0).ToList(),
                Camel((i + 1 < previous.Count ? previous[i + 1].Nudge : nudge)?.ToString()),
                i + 1 < previous.Count ? previous[i + 1].FeedbackText : words)).ToList(),
            candidates.Where(c => facts.ContainsKey(c.TmdbId)).Select(c => facts[c.TmdbId]).ToList());
        var advised = await advisor.PickForMoodAsync(MoodTurn.MaxPicks, input, ct);

        var byTmdb = candidates.ToDictionary(c => c.TmdbId, c => c.FilmId);
        var picks = (advised ?? []).Select(p => (byTmdb[p.TmdbId], p.Reason)).ToList();
        picks.AddRange(candidates.Where(c => picks.All(p => p.Item1 != c.FilmId))
            .Take(MoodTurn.MaxPicks - picks.Count)
            .Select(c => (c.FilmId, (string?)null)));
        return MoodTurn.Create(mood.Id, previous.Count + 1, nudge, words, feedbackIgnored, picks, advised is null, time.GetUtcNow());
    }

    /// <summary>
    /// What a nudge changes before the next turn (ADR-0038): <c>shorter</c> lowers the runtime limit, <c>older</c> /
    /// <c>newer</c> move the years away from the middle year of the films just shown, <c>seenThese</c> marks those films
    /// seen in the library. The others only steer the search and the AI.
    /// </summary>
    private async Task ApplyNudgeAsync(MoodQuery mood, MoodNudge? nudge, MoodTurn shown, Guid userId, CancellationToken ct)
    {
        switch (nudge)
        {
            case MoodNudge.Shorter:
                mood.Narrow([], Math.Max(ShortestRuntime, (mood.MaxRuntimeMinutes ?? 120) - ShorterBy), null, null);
                break;
            case MoodNudge.Older or MoodNudge.Newer when await MiddleYearAsync(shown, ct) is { } year:
                if (nudge == MoodNudge.Older)
                {
                    mood.Narrow([], null, null, year - YearsAway);
                }
                else
                {
                    mood.Narrow([], null, Math.Min(year + YearsAway, time.GetUtcNow().Year - 1), null);
                }

                break;
            case MoodNudge.SeenThese:
                await MarkSeenAsync(userId, shown.FilmIds, ct);
                break;
        }
    }

    private async Task<int?> MiddleYearAsync(MoodTurn turn, CancellationToken ct)
    {
        var years = await db.Films.AsNoTracking()
            .Where(f => turn.FilmIds.Contains(f.Id) && f.ReleaseYear != null)
            .Select(f => f.ReleaseYear!.Value)
            .ToListAsync(ct);
        return years.Count == 0 ? null : years.Order().ElementAt(years.Count / 2);
    }

    /// <summary>The library effect of "Seen these" (as an "up" swipe without "loved", api-contract.md §5).</summary>
    private async Task MarkSeenAsync(Guid userId, Guid[] filmIds, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var rows = await db.UserFilms.Where(u => u.UserId == userId && filmIds.Contains(u.FilmId)).ToDictionaryAsync(u => u.FilmId, ct);
        foreach (var filmId in filmIds)
        {
            if (!rows.TryGetValue(filmId, out var row))
            {
                row = UserFilm.Create(userId, filmId, now);
                db.UserFilms.Add(row);
            }

            row.MarkSeen(loved: false, now);
        }
    }

    /// <summary>
    /// The words to search by: the mood text (when used), the chips' meanings, the parsed keywords, every refine that was a
    /// mood and the lighter/darker nudges. Null when there is nothing to say.
    /// </summary>
    private static string? Describe(MoodQuery mood, IEnumerable<(MoodNudge? Nudge, string? Words)> refines)
    {
        var parts = new List<string>();
        if (!mood.TextIgnored && mood.Text is { } text)
        {
            parts.Add(text);
        }

        parts.AddRange(mood.Moods.Select(m => ChipWords[m]));
        if (mood.Keywords.Length > 0)
        {
            parts.Add(string.Join(", ", mood.Keywords));
        }

        foreach (var (nudge, words) in refines)
        {
            parts.Add(words ?? "");
            parts.Add(nudge is { } n ? NudgeWords.GetValueOrDefault(n, "") : "");
        }

        var description = string.Join(". ", parts.Where(p => p.Length > 0));
        return description.Length == 0 ? null : description;
    }

    /// <summary>The genres of films the user loved or rated well, and of those they rated low or turned down ("Not for me").</summary>
    private async Task<PickTaste> PickTasteAsync(Guid userId, CancellationToken ct)
    {
        var library = await db.UserFilms.AsNoTracking()
            .Where(u => u.UserId == userId && (u.Liked || u.RatingHalfStars != null))
            .OrderByDescending(u => u.UpdatedAt)
            .Take(LibraryTasteLimit)
            .Join(db.FilmFacts.AsNoTracking(), u => u.FilmId, ff => ff.FilmId, (u, ff) => new { u.Liked, u.RatingHalfStars, ff.Genres })
            .ToListAsync(ct);
        var dismissed = await db.TasteDismissals.AsNoTracking()
            .Where(d => d.UserId == userId)
            .Join(db.FilmFacts.AsNoTracking(), d => d.FilmId, ff => ff.FilmId, (d, ff) => ff.Genres)
            .ToListAsync(ct);
        var weighed = library.Select(l => (l.Genres, Weight: DeckSignals.OfLibrary(l.Liked, onWatchlist: false, UserFilm.ToRating(l.RatingHalfStars)))).ToList();
        return new PickTaste(
            PickTaste.MostFrequent(weighed.Where(l => l.Weight > 0).Select(l => l.Genres)),
            PickTaste.MostFrequent(weighed.Where(l => l.Weight < 0).Select(l => l.Genres).Concat(dismissed)));
    }

    /// <summary>The caller's picks session: their own solo mood query with its turns, oldest first. A deck's mood has no turns.</summary>
    private async Task<(MoodQuery Mood, List<MoodTurn> Turns)?> LoadAsync(Guid moodId, Guid userId, CancellationToken ct)
    {
        var mood = await db.MoodQueries.SingleOrDefaultAsync(m => m.Id == moodId && m.UserId == userId && m.RoomMemberId == null, ct);
        if (mood is null)
        {
            return null;
        }

        var turns = await db.MoodTurns.Where(t => t.MoodQueryId == moodId).OrderBy(t => t.Index).ToListAsync(ct);
        return turns.Count == 0 ? null : (mood, turns);
    }

    private async Task<MoodPicksDto> DtoAsync(MoodQuery mood, List<MoodTurn> turns, CancellationToken ct)
    {
        var ids = turns.SelectMany(t => t.FilmIds).Distinct().ToList();
        var tmdbIds = await db.Films.AsNoTracking().Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.TmdbId, ct);
        var byTmdb = await db.Films.AsNoTracking().Where(f => ids.Contains(f.Id)).Select(FilmProjections.Dto).ToDictionaryAsync(f => f.TmdbId, ct);
        var dtos = tmdbIds.ToDictionary(p => p.Key, p => byTmdb[p.Value]);
        var turnDtos = turns.Select(t => new MoodTurnDto(
            t.Index,
            t.Nudge,
            t.FeedbackIgnored,
            t.ReasonsUnavailable,
            t.FilmIds.Select((id, i) => new MoodPickDto(dtos[id], MoodTurn.ReasonAt(t.Reasons, i))).ToList())).ToList();
        return new MoodPicksDto(mood.Id, MoodQueryDtos.From(mood), turnDtos, MoodTurn.MaxTurns, turns.Count < MoodTurn.MaxTurns);
    }

    private static string? Camel(string? name) => name is null ? null : JsonNamingPolicy.CamelCase.ConvertName(name);

    private Guid? UserId() => current.Actor is { IsUser: true } actor ? actor.Id : null;
}
