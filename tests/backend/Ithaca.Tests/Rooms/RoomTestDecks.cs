using Ithaca.Domain.Decks;
using Ithaca.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Rooms;

/// <summary>
/// Sets a started room's round to known films. The shared catalog holds other tests' films (some with vectors), and a
/// close call recommends films like the ones said yes to (ADR-0034), so tests that count picks deal their own films.
/// </summary>
internal static class RoomTestDecks
{
    /// <summary>Replaces the room's freshly dealt round (no votes yet) with <paramref name="tmdbIds"/>, in order.</summary>
    public static async Task ReplaceAsync(IServiceProvider services, Guid roomId, IEnumerable<int> tmdbIds, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var deckId = await db.Decks.Where(d => d.RoomId == roomId).Select(d => d.Id).SingleAsync(ct);
        await db.DeckItems.Where(i => i.DeckId == deckId).ExecuteDeleteAsync(ct);
        var ids = tmdbIds.ToList();
        var films = await db.Films.Where(f => ids.Contains(f.TmdbId)).ToDictionaryAsync(f => f.TmdbId, f => f.Id, ct);
        db.DeckItems.AddRange(ids.Select((tmdbId, i) => DeckItem.Create(deckId, films[tmdbId], i + 1, DateTimeOffset.UtcNow)));
        await db.SaveChangesAsync(ct);
    }
}
