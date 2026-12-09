using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ithaca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TasteRoomRefresh : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "result_round",
                table: "rooms",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid[]>(
                name: "result_shown_films",
                table: "rooms",
                type: "uuid[]",
                nullable: false,
                defaultValue: new Guid[0]);

            // Blends decided before this migration: their films were the first round's (ADR-0036).
            migrationBuilder.Sql("UPDATE rooms SET result_shown_films = result_recommendations WHERE result_kind = 'Blend';");

            migrationBuilder.CreateTable(
                name: "room_result_rejections",
                columns: table => new
                {
                    room_id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    round = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_room_result_rejections", x => new { x.room_id, x.room_member_id, x.round });
                    table.ForeignKey(
                        name: "fk_room_result_rejections_room_members_room_member_id",
                        column: x => x.room_member_id,
                        principalTable: "room_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_room_result_rejections_rooms_room_id",
                        column: x => x.room_id,
                        principalTable: "rooms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_room_result_rejections_room_member_id",
                table: "room_result_rejections",
                column: "room_member_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "room_result_rejections");

            migrationBuilder.DropColumn(
                name: "result_round",
                table: "rooms");

            migrationBuilder.DropColumn(
                name: "result_shown_films",
                table: "rooms");
        }
    }
}
