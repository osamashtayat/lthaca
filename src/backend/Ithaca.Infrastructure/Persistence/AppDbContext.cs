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

    public DbSet<Film> Films => Set<Film>();

    public DbSet<FilmFacts> FilmFacts => Set<FilmFacts>();

    public DbSet<FilmTrailer> FilmTrailers => Set<FilmTrailer>();

    public DbSet<Guest> Guests => Set<Guest>();

    public DbSet<UserFilm> UserFilms => Set<UserFilm>();

    public DbSet<MoodQuery> MoodQueries => Set<MoodQuery>();

    public DbSet<Deck> Decks => Set<Deck>();

    public DbSet<DeckItem> DeckItems => Set<DeckItem>();

    public DbSet<Swipe> Swipes => Set<Swipe>();

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<RoomMember> RoomMembers => Set<RoomMember>();

    public DbSet<Vote> Votes => Set<Vote>();

    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();

    public DbSet<ImportItem> ImportItems => Set<ImportItem>();

    public DbSet<LetterboxdFilmLink> LetterboxdFilmLinks => Set<LetterboxdFilmLink>();

    public DbSet<TasteDismissal> TasteDismissals => Set<TasteDismissal>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    IQueryable<UserReadModel> IAppDbContext.Users =>
        Users.AsNoTracking().Select(u => new UserReadModel { Id = u.Id, Email = u.Email!, DisplayName = u.DisplayName, CreatedAt = u.CreatedAt });

    public IQueryable<Film> NearestFirst(IQueryable<Film> films, float[] vector)
    {
        ArgumentNullException.ThrowIfNull(films);
        ArgumentNullException.ThrowIfNull(vector);
        var target = new Vector(vector);
        return films.OrderBy(f => f.Embedding!.CosineDistance(target));
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasPostgresExtension(VectorExtension);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
