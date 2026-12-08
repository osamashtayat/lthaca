using Ithaca.Domain.Films;
using Ithaca.Domain.Taste;
using Ithaca.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ithaca.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>taste_dismissals</c>: "Not for me" on recommendations (ADR-0033), one row per user and film. Deleting a user deletes
/// their rows (cascade); the film FK is <c>ON DELETE RESTRICT</c> like <c>user_films</c> (ADR-0019).
/// </summary>
internal sealed class TasteDismissalConfiguration : IEntityTypeConfiguration<TasteDismissal>
{
    public void Configure(EntityTypeBuilder<TasteDismissal> builder)
    {
        builder.ToTable("taste_dismissals");
        builder.HasKey(d => new { d.UserId, d.FilmId });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Film>().WithMany().HasForeignKey(d => d.FilmId).OnDelete(DeleteBehavior.Restrict);

        // Film id first: "is this film referenced?" (catalog refresh and purge) stays indexed.
        builder.HasIndex(d => d.FilmId).HasDatabaseName("ix_taste_dismissals_film_id");
        builder.HasIndex(d => new { d.UserId, d.CreatedAt }).HasDatabaseName("ix_taste_dismissals_user_id_created_at");
    }
}
