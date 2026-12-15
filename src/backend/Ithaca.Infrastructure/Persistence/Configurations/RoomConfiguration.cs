using Ithaca.Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ithaca.Infrastructure.Persistence.Configurations;

/// <summary><c>rooms</c>: group sessions, found by their unique upper-case code (BE-10), and their result once decided (BE-12).</summary>
internal sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public const string CodeIndex = "ux_rooms_code";

    /// <summary>At most one room runs back a given room (ADR-0044): a double tap on "Run it back" hits this.</summary>
    public const string PreviousRoomIndex = "ux_rooms_previous_room_id";

    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("rooms");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Code).HasMaxLength(RoomCode.Length).IsRequired();
        builder.HasIndex(r => r.Code).IsUnique().HasDatabaseName(CodeIndex);
        builder.Property(r => r.Name).HasMaxLength(Room.NameMaxLength).IsRequired();
        builder.Property(r => r.Mode).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.ResultKind).HasConversion<string>().HasMaxLength(20);
        builder.PrimitiveCollection(r => r.ResultPicks).IsRequired();
        builder.PrimitiveCollection(r => r.ResultRecommendations).IsRequired(); // film ids, ADR-0034
        builder.PrimitiveCollection(r => r.ResultMatches).IsRequired(); // a taste room's blend, ADR-0035
        builder.PrimitiveCollection(r => r.ResultBecause).IsRequired();
        builder.Property(r => r.ResultRound).HasDefaultValue(1); // a taste room's blend round, ADR-0036
        builder.PrimitiveCollection(r => r.ResultShownFilms).IsRequired(); // film ids of every blend round
        builder.PrimitiveCollection(r => r.ResultMembers).IsRequired();
        builder.PrimitiveCollection(r => r.ResultVotes).IsRequired();
        builder.PrimitiveCollection(r => r.ResultReasons); // null until the AI explained the picks (BE-13)
        builder.Property(r => r.WatchingFilmId); // a film id like the result's (no FK, ADR-0044)
        builder.HasIndex(r => r.PreviousRoomId).IsUnique().HasDatabaseName(PreviousRoomIndex);
        builder.HasOne<Room>().WithMany().HasForeignKey(r => r.PreviousRoomId).OnDelete(DeleteBehavior.SetNull);

        // Postgres' xmin as an optimistic concurrency token (no column of ours): a start that races a close (or the last
        // member leaving) can't overwrite the other's status; the loser sees a write conflict and decides again (BE-11).
        builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").IsRowVersion();
    }
}
