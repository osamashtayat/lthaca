using Ithaca.Application.Users;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Moods;
using Ithaca.Domain.Films;
using Ithaca.Domain.Imports;
using Ithaca.Domain.Library;
using Ithaca.Domain.Rooms;
using Ithaca.Domain.Taste;
using Ithaca.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Ithaca.Application.Common;

/// <summary>
/// The Application layer's unit of work (ADR-0001). Only use-case services use it, and they call
/// <see cref="SaveChangesAsync"/> exactly once per use case. Entity sets are added as their features land;
/// there is deliberately no generic repository.
/// </summary>
public interface IAppDbContext
{
    DbSet<Film> Films { get; }

    /// <summary>Wikidata facts per film (ADR-0017): the only film data AI may see.</summary>
    DbSet<FilmFacts> FilmFacts { get; }

    /// <summary>The trailer cache (ADR-0003): TMDB data, at most <see cref="FilmTrailer.MaxAge"/> old (ADR-0017).</summary>
    DbSet<FilmTrailer> FilmTrailers { get; }

    /// <summary>Registered users, read-only: accounts are created and changed through <c>ISessionManager</c> (Identity).</summary>
    IQueryable<UserReadModel> Users { get; }

    DbSet<Guest> Guests { get; }

    /// <summary>My Cinema: a user's flags and rating per film. Referencing a film keeps it from being purged (ADR-0019).</summary>
    DbSet<UserFilm> UserFilms { get; }

    /// <summary>Mood requests and the filters derived from them (glossary: <c>MoodQuery</c>).</summary>
    DbSet<MoodQuery> MoodQueries { get; }

    /// <summary>Rounds of by-mood picks (glossary: <c>MoodTurn</c>, ADR-0038).</summary>
    DbSet<MoodTurn> MoodTurns { get; }

    /// <summary>Solo decks (glossary: <c>Deck</c>).</summary>
    DbSet<Deck> Decks { get; }

    /// <summary>Cards in a deck. Referencing a film keeps it from being purged (ADR-0019).</summary>
    DbSet<DeckItem> DeckItems { get; }

    /// <summary>Solo swipes, one per deck item (glossary: <c>Swipe</c>).</summary>
    DbSet<Swipe> Swipes { get; }

    /// <summary>Group rooms (glossary: <c>Room</c>).</summary>
    DbSet<Room> Rooms { get; }

    /// <summary>Users and guests in rooms, present or left (glossary: <c>RoomMember</c>).</summary>
    DbSet<RoomMember> RoomMembers { get; }

    /// <summary>"None of these" on a taste room's blend, per member and round (ADR-0036).</summary>
    DbSet<RoomResultRejection> RoomResultRejections { get; }

    /// <summary>Room members' votes on their room's shared deck, one per card and member (glossary: <c>Vote</c>).</summary>
    DbSet<Vote> Votes { get; }

    /// <summary>Letterboxd imports (glossary: <c>ImportJob</c>), at most one queued or running per user.</summary>
    DbSet<ImportJob> ImportJobs { get; }

    /// <summary>An import's parsed films: pending, or the not-found list of the user's latest import (ADR-0024).</summary>
    DbSet<ImportItem> ImportItems { get; }

    /// <summary>Letterboxd URI → TMDB id matches remembered from earlier imports (ids only).</summary>
    DbSet<LetterboxdFilmLink> LetterboxdFilmLinks { get; }

    /// <summary>
    /// <paramref name="films"/> nearest first to <paramref name="vector"/> by cosine distance, in SQL (pgvector <c>&lt;=&gt;</c>,
    /// the HNSW index on <c>films.embedding</c>, ADR-0002). Films without an embedding sort last; compare only vectors of
    /// one model (filter on <see cref="Film.EmbeddingModel"/> first).
    /// </summary>
    IQueryable<Film> NearestFirst(IQueryable<Film> films, float[] vector);

    /// <summary>"Not for me" on By taste recommendations (glossary: <c>TasteDismissal</c>, ADR-0033).</summary>
    DbSet<TasteDismissal> TasteDismissals { get; }

    /// <summary>
    /// Up to <paramref name="count"/> of <paramref name="films"/> nearest to <paramref name="vector"/> by cosine distance,
    /// with their similarity, nearest first. Unlike <see cref="NearestFirst"/> it can return more than pgvector's
    /// <c>hnsw.ef_search</c> (40) rows even when <paramref name="films"/> filters many out: it widens the HNSW scan for this
    /// one query (iterative scan, pgvector ≥ 0.8, BE-25) in a transaction of its own; inside a caller's open transaction the
    /// wider scan settings last until that transaction ends. Pass only films that have an embedding of the vector's model.
    /// </summary>
    Task<IReadOnlyList<NearestFilm>> NearestAsync(IQueryable<Film> films, float[] vector, int count, CancellationToken ct);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
