using Ithaca.Application.Common;
using Ithaca.Application.Decks;
using Ithaca.Application.Taste;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Moods;
using Ithaca.Domain.Rooms;
using Ithaca.Domain.Taste;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Rooms;

/// <summary>
/// Which films a room gets (a collaborator of <see cref="RoomDeckService"/> and <see cref="RoomReferee"/>, not a use-case
/// service): its deck rounds, the films a close call recommends (ADR-0034), and a taste room's blend (ADR-0035). All use
/// the room's own limits, so a recommendation fits the same moods, runtime and hard nos as the deck. Adds nothing to save
/// on its own except dealt items.
/// </summary>
public sealed class RoomDealer(IAppDbContext db, TasteProfileReader tastes, TasteFinder finder, DeckDealer dealer)
{
    /// <summary>
    /// A round for the room from its present members' moods (mood rooms) and hard nos; topped up by the sampler, hard nos
    /// still excluded, when the moods leave too few films. The combined mood genres also lean the picks (one strong signal).
    /// A room that runs another back never deals the films that room was shown (ADR-0044). Taste rooms don't swipe
    /// (<see cref="BlendAsync"/>).
    /// </summary>
    public async Task<List<DeckItem>> DealAsync(Guid deckId, Guid roomId, RoomMode mode, int dealt, int count, DateTimeOffset now, CancellationToken ct)
    {
        var (filters, filter) = await FiltersAsync(roomId, mode, ct);
        IReadOnlyList<DeckSignal> signals = filter.IncludeGenres.Count > 0 ? [new DeckSignal(filter.IncludeGenres, null, null, DeckSignals.MoodWeight)] : [];
        var previous = await PreviousRoomFilmsAsync(roomId, ct);
        // As a query: the dealer composes it into its own (a list can't be one).
        var excluded = previous.Count > 0 ? db.Films.Where(f => previous.Contains(f.Id)).Select(f => f.Id) : null;
        return await dealer.DealAsync(deckId, dealt, count, filters, excluded, signals, embeddingModel: null, taste: null, now, ct);
    }

    /// <summary>
    /// A taste room's result (ADR-0035, ADR-0029): the films of every present <b>ready</b> member — users' liked/rated
    /// library rows and guests' room picks (+1 each) — pooled into one taste (<see cref="TasteProfileReader.PooledTasteAsync"/>)
    /// and recommended like solo By taste (<see cref="TasteFinder"/>), the best <see cref="RoomResultRules.MaxBlendPicks"/>.
    /// Never a film a present user has seen, liked, rated or dismissed, nor a film a present guest picked, nor one any
    /// present member's hard nos rule out. <c>because</c> names pooled films, never whose they are. Empty when nobody's
    /// taste counts. A refresh (ADR-0036) passes the films the room has been shown as <paramref name="excludedFilms"/>; a
    /// room that runs another back also leaves out the films that room was shown (ADR-0044).
    /// </summary>
    public async Task<IReadOnlyList<BlendPick>> BlendAsync(Guid roomId, IReadOnlyCollection<Guid>? excludedFilms, CancellationToken ct)
    {
        var userIds = PresentUserIds(roomId);
        var ready = new List<Guid>();
        foreach (var userId in await userIds.ToListAsync(ct))
        {
            if (await tastes.IsReadyAsync(userId, ct))
            {
                ready.Add(userId);
            }
        }

        var guestPicks = (await db.RoomMembers.AsNoTracking()
                .Where(m => m.RoomId == roomId && m.LeftAt == null && m.GuestId != null && m.TastePickFilmIds.Length > 0)
                .Select(m => m.TastePickFilmIds)
                .ToListAsync(ct))
            .SelectMany(ids => ids)
            .ToList();

        if (await tastes.PooledTasteAsync(ready, guestPicks, ct) is not { } taste)
        {
            return [];
        }

        var (filters, _) = await FiltersAsync(roomId, RoomMode.Taste, ct);
        var known = db.UserFilms.Where(u => userIds.Contains(u.UserId) && (u.Seen || u.Liked || u.RatingHalfStars != null)).Select(u => u.FilmId);
        var dismissed = db.TasteDismissals.Where(d => userIds.Contains(d.UserId)).Select(d => d.FilmId);
        var films = dealer.Filtered(db.Films.AsNoTracking(), filters[0]).Where(f => !known.Contains(f.Id) && !dismissed.Contains(f.Id));
        if (guestPicks.Count > 0)
        {
            var pickedByGuests = guestPicks.Distinct().ToList();
            films = films.Where(f => !pickedByGuests.Contains(f.Id));
        }

        var shown = (excludedFilms ?? []).Concat(await PreviousRoomFilmsAsync(roomId, ct)).Distinct().ToList();
        if (shown.Count > 0)
        {
            films = films.Where(f => !shown.Contains(f.Id));
        }

        var picks = await finder.FindAsync(taste, films, RoomResultRules.MaxBlendPicks, ct);
        return picks.Select(p => new BlendPick(p.FilmId, p.Match, [.. p.BecauseTmdbIds.Take(RoomResultRules.MaxBlendBecause)])).ToList();
    }

    /// <summary>
    /// Up to <see cref="RoomResultRules.MaxRecommendations"/> films outside the deck nearest to the films the group said yes
    /// to, each counted by its yes votes (the vectors of the model most of them use). Within the room's limits, never a film
    /// a present user has seen, nor one the room this one runs back was shown (ADR-0044). None when nobody said yes or the
    /// films have no vectors.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> RecommendAsync(Guid deckId, Guid roomId, RoomMode mode, IReadOnlyList<CardTally> cards, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var yes = cards.Where(c => c.Yes > 0).ToDictionary(c => c.FilmId, c => c.Yes);
        if (yes.Count == 0)
        {
            return [];
        }

        var filmIds = yes.Keys.ToList();
        var vectors = await db.Films.AsNoTracking()
            .Where(f => filmIds.Contains(f.Id) && f.Embedding != null && f.EmbeddingModel != null)
            .Select(f => new { f.Id, f.Embedding, f.EmbeddingModel })
            .ToListAsync(ct);
        var model = vectors.GroupBy(v => v.EmbeddingModel!, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .FirstOrDefault();
        if (model is null || TasteProfile.Build(model.Select(v => new TasteFilm(v.Embedding!, yes[v.Id])), model.Key) is not { } liked)
        {
            return [];
        }

        var (filters, _) = await FiltersAsync(roomId, mode, ct);
        var previous = await PreviousRoomFilmsAsync(roomId, ct);
        var excluded = SeenBy(PresentUserIds(roomId));
        if (previous.Count > 0)
        {
            excluded = excluded.Concat(db.Films.Where(f => previous.Contains(f.Id)).Select(f => f.Id));
        }

        return await dealer.NearestAsync(deckId, filters, excluded, liked, RoomResultRules.MaxRecommendations, ct);
    }

    /// <summary>The room's filter from present members' moods and hard nos, then (if it does more) the hard nos alone.</summary>
    private async Task<(IReadOnlyList<DeckFilter> Filters, DeckFilter Filter)> FiltersAsync(Guid roomId, RoomMode mode, CancellationToken ct)
    {
        var present = db.RoomMembers.AsNoTracking().Where(m => m.RoomId == roomId && m.LeftAt == null);
        var hardNos = (await present.Select(m => m.HardNos).ToListAsync(ct)).SelectMany(h => h);
        var memberMoods = mode == RoomMode.Mood
            ? await db.MoodQueries.AsNoTracking().Where(q => present.Any(m => m.Id == q.RoomMemberId)).ToListAsync(ct)
            : [];
        var filter = DeckFilter.ForRoom(memberMoods, hardNos);
        return (filter.IsOnlyHardNos ? [filter] : [filter, filter.OnlyHardNos()], filter);
    }

    /// <summary>
    /// Every film the room this one runs back was shown (ADR-0044): its deck and its result's films outside the deck
    /// (a close call's recommendations, every round of a taste blend). Empty for a room that runs nothing back.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> PreviousRoomFilmsAsync(Guid roomId, CancellationToken ct)
    {
        var previous = await db.Rooms.AsNoTracking()
            .Where(r => r.Id == roomId && r.PreviousRoomId != null)
            .Join(db.Rooms, r => r.PreviousRoomId, p => (Guid?)p.Id, (r, p) => new { p.Id, p.ResultRecommendations, p.ResultShownFilms })
            .SingleOrDefaultAsync(ct);
        if (previous is null)
        {
            return [];
        }

        var deck = await db.DeckItems.AsNoTracking()
            .Where(i => db.Decks.Any(d => d.Id == i.DeckId && d.RoomId == previous.Id))
            .Select(i => i.FilmId)
            .ToListAsync(ct);
        return [.. deck.Concat(previous.ResultRecommendations).Concat(previous.ResultShownFilms).Distinct()];
    }

    private IQueryable<Guid> PresentUserIds(Guid roomId) =>
        db.RoomMembers.AsNoTracking().Where(m => m.RoomId == roomId && m.LeftAt == null && m.UserId != null).Select(m => m.UserId!.Value);

    private IQueryable<Guid> SeenBy(IQueryable<Guid> userIds) =>
        db.UserFilms.Where(u => u.Seen && userIds.Contains(u.UserId)).Select(u => u.FilmId);
}
