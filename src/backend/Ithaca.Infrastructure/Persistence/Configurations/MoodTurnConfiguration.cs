using Ithaca.Domain.Moods;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ithaca.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>mood_turns</c>: the rounds of by-mood picks (ADR-0038), at most <see cref="MoodTurn.MaxTurns"/> per mood query, one per
/// index. Film ids and reasons are parallel arrays. Deleted with the mood query (and so with the user). Films aren't
/// foreign keys here: they are never purged (ADR-0019).
/// </summary>
internal sealed class MoodTurnConfiguration : IEntityTypeConfiguration<MoodTurn>
{
    public void Configure(EntityTypeBuilder<MoodTurn> builder)
    {
        builder.ToTable("mood_turns", t =>
            t.HasCheckConstraint("ck_mood_turns_index", $"\"index\" BETWEEN 1 AND {MoodTurn.MaxTurns}"));
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasOne<MoodQuery>().WithMany().HasForeignKey(t => t.MoodQueryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(t => new { t.MoodQueryId, t.Index }).IsUnique().HasDatabaseName("ux_mood_turns_mood_query_id_index");
        builder.Property(t => t.Nudge).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.FeedbackText).HasMaxLength(MoodQuery.TextMaxLength);
        builder.Property(t => t.FilmIds).IsRequired();
        builder.Property(t => t.Reasons).IsRequired();
    }
}
