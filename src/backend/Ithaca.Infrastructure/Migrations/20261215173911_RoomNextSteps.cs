using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ithaca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RoomNextSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "previous_room_id",
                table: "rooms",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "watching_film_id",
                table: "rooms",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_rooms_previous_room_id",
                table: "rooms",
                column: "previous_room_id",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_rooms_rooms_previous_room_id",
                table: "rooms",
                column: "previous_room_id",
                principalTable: "rooms",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_rooms_rooms_previous_room_id",
                table: "rooms");

            migrationBuilder.DropIndex(
                name: "ux_rooms_previous_room_id",
                table: "rooms");

            migrationBuilder.DropColumn(
                name: "previous_room_id",
                table: "rooms");

            migrationBuilder.DropColumn(
                name: "watching_film_id",
                table: "rooms");
        }
    }
}
