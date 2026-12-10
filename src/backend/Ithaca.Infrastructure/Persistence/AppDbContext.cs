using System.Globalization;
using Ithaca.Application.Common;
using Ithaca.Application.Users;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Films;
using Ithaca.Domain.Imports;
using Ithaca.Domain.Library;
using Ithaca.Domain.Moods;
using Ithaca.Domain.Rooms;
using Ithaca.Domain.Taste;
using Ithaca.Domain.Users;
using Ithaca.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace Ithaca.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context, including ASP.NET Core Identity's user tables (no roles: <c>IdentityUserContext</c>) and
/// ASP.NET Core Data Protection's key ring (<see cref="IDataProtectionKeyContext"/>, issue #64). Entity sets and
/// configurations are added per feature.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityUserContext<ApplicationUser, Guid>(options), IAppDbContext, IDataProtectionKeyContext
{
    /// <summary>The pgvector extension; created by the initial migration (ADR-0002).</summary>
    public const string VectorExtension = "vector";

    /// <summary>pgvector's default <c>hnsw.ef_search</c>.</summary>
    private const int DefaultEfSearch = 40;

    /// <summary>The largest <c>hnsw.ef_search</c> pgvector accepts.</summary>
    private const int MaxEfSearch = 1000;

    public DbSet<Film> Films => Set<Film>();

    public DbSet<FilmFacts> FilmFacts => Set<FilmFacts>();

    public DbSet<FilmTrailer> FilmTrailers => Set<FilmTrailer>();

    public DbSet<Guest> Guests => Set<Guest>();

    public DbSet<UserFilm> UserFilms => Set<UserFilm>();

    public DbSet<MoodQuery> MoodQueries => Set<MoodQuery>();

    public DbSet<MoodTurn> MoodTurns => Set<MoodTurn>();

    public DbSet<Deck> Decks => Set<Deck>();

    public DbSet<DeckItem> DeckItems => Set<DeckItem>();

    public DbSet<Swipe> Swipes => Set<Swipe>();

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<RoomMember> RoomMembers => Set<RoomMember>();

    public DbSet<RoomResultRejection> RoomResultRejections => Set<RoomResultRejection>();

    public DbSet<Vote> Votes => Set<Vote>();

    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();

    public DbSet<ImportItem> ImportItems => Set<ImportItem>();

    public DbSet<LetterboxdFilmLink> LetterboxdFilmLinks => Set<LetterboxdFilmLink>();

    public DbSet<TasteDismissal> TasteDismissals => Set<TasteDismissal>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    IQueryable<UserReadModel> IAppDbContext.Users =>
        Users.AsNoTracking().Select(u => new UserReadModel
        {
            Id = u.Id,
            Email = u.Email ?? "",
            DisplayName = u.DisplayName,
            CreatedAt = u.CreatedAt,
            EmailConfirmed = u.EmailConfirmed,
            IsAnonymous = u.IsAnonymous,
            MergedInto = u.MergedInto,
            LastSeenAt = u.LastSeenAt,
        });

    public IQueryable<Film> NearestFirst(IQueryable<Film> films, float[] vector)
    {
        ArgumentNullException.ThrowIfNull(films);
        ArgumentNullException.ThrowIfNull(vector);
        var target = new Vector(vector);
        return films.OrderBy(f => f.Embedding!.CosineDistance(target));
    }

    public async Task<IReadOnlyList<NearestFilm>> NearestAsync(IQueryable<Film> films, float[] vector, int count, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(films);
        ArgumentNullException.ThrowIfNull(vector);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var target = new Vector(vector);
        var nearest = films
            .OrderBy(f => f.Embedding!.CosineDistance(target))
            .Take(count)
            .Select(f => new { f.Id, Distance = f.Embedding!.CosineDistance(target) });

        // An HNSW scan stops after hnsw.ef_search candidates, before the query's filters; iterative scan keeps going
        // (up to hnsw.max_scan_tuples) until enough rows pass them. relaxed_order may return rows slightly out of order,
        // so they are sorted again below. set_config(…, true) is SET LOCAL: it ends with the transaction, which is ours
        // unless the caller already has one open.
        var efSearch = Math.Clamp(count, DefaultEfSearch, MaxEfSearch).ToString(CultureInfo.InvariantCulture);
        var transaction = Database.CurrentTransaction is null ? await Database.BeginTransactionAsync(ct) : null;
        await using (transaction)
        {
            await Database.ExecuteSqlAsync(
                $"SELECT set_config('hnsw.iterative_scan', 'relaxed_order', true), set_config('hnsw.ef_search', {efSearch}, true)", ct);
            var rows = await nearest.ToListAsync(ct);
            if (transaction is not null)
            {
                await transaction.CommitAsync(ct);
            }

            return rows.OrderBy(r => r.Distance).Select(r => new NearestFilm(r.Id, 1 - r.Distance)).ToList();
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasPostgresExtension(VectorExtension);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
