using Ithaca.Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ithaca.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>room_result_rejections</c>: a member's "None of these" on a taste room's blend, one per room, member and round
/// (ADR-0036). Deleted with the member (and so with the guest, the user or the room) or the room.
/// </summary>
internal sealed class RoomResultRejectionConfiguration : IEntityTypeConfiguration<RoomResultRejection>
{
    public void Configure(EntityTypeBuilder<RoomResultRejection> builder)
    {
        builder.ToTable("room_result_rejections");
        builder.HasKey(r => new { r.RoomId, r.RoomMemberId, r.Round });
        builder.HasOne<Room>().WithMany().HasForeignKey(r => r.RoomId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<RoomMember>().WithMany().HasForeignKey(r => r.RoomMemberId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => r.RoomMemberId).HasDatabaseName("ix_room_result_rejections_room_member_id");
    }
}
