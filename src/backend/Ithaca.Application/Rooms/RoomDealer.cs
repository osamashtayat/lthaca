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
/// service): its deck rounds, and the films a close call recommends (ADR-0034). Both use the room's own limits, so a
/// recommendation fits the same moods, runtime and hard nos as the deck. Adds nothing to save on its own except dealt items.
/// </summary>
public sealed class RoomDealer(IAppDbContext db, TasteProfileReader tastes, DeckDealer dealer)
{
    /// <summary>
    /// A round for the room from its present members' moods (mood rooms) and hard nos; topped up by the sampler, hard nos
    /// still excluded, when the moods leave too few films. The combined mood genres also lean the picks (one strong signal).
    /// Taste rooms: the picks lean towards the present users' blended taste, and films any present user has seen are skipped.
    /// </summary>
    public async Task<List<DeckItem>> DealAsync(Guid deckId, Guid roomId, RoomMode mode, int dealt, int count, DateTimeOffset now, CancellationToken ct)
    {
        var (filters, filter) = await FiltersAsync(roomId, mode, ct);
        IReadOnlyList<DeckSignal> signals = filter.IncludeGenres.Count > 0 ? [new DeckSignal(filter.IncludeGenres, null, null, DeckSignals.MoodWeight)] : [];
        if (mode != RoomMode.Taste)
        {
            return await dealer.DealAsync(deckId, dealt, count, filters, excludedFilms: null, signals, embeddingModel: null, taste: null, now, ct);
        }

        var userIds = PresentUserIds(roomId);
        var taste = await tastes.BlendAsync(await userIds.ToListAsync(ct), ct);
        return await dealer.DealAsync(deckId, dealt, count, filters, SeenBy(userIds), signals, taste?.EmbeddingModel, taste, now, ct);
    }

    /// <summary>
    /// Up to <see cref="RoomResultRules.MaxRecommendations"/> films outside the deck nearest to the films the group said yes
    /// to, each counted by its yes votes (the vectors of the model most of them use). Within the room's limits, never a film
    /// a present user has seen. None when nobody said yes or the films have no vectors.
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
        return await dealer.NearestAsync(deckId, filters, SeenBy(PresentUserIds(roomId)), liked, RoomResultRules.MaxRecommendations, ct);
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

    private IQueryable<Guid> PresentUserIds(Guid roomId) =>
        db.RoomMembers.AsNoTracking().Where(m => m.RoomId == roomId && m.LeftAt == null && m.UserId != null).Select(m => m.UserId!.Value);

    private IQueryable<Guid> SeenBy(IQueryable<Guid> userIds) =>
        db.UserFilms.Where(u => u.Seen && userIds.Contains(u.UserId)).Select(u => u.FilmId);
}
