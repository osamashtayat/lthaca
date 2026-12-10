using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ithaca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMoodTurns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mood_turns",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mood_query_id = table.Column<Guid>(type: "uuid", nullable: false),
                    index = table.Column<int>(type: "integer", nullable: false),
                    nudge = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    feedback_text = table.Column<string>(type: "character varying(280)", maxLength: 280, nullable: true),
                    feedback_ignored = table.Column<bool>(type: "boolean", nullable: false),
                    reasons_unavailable = table.Column<bool>(type: "boolean", nullable: false),
                    film_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    reasons = table.Column<string[]>(type: "text[]", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mood_turns", x => x.id);
                    table.CheckConstraint("ck_mood_turns_index", "\"index\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "fk_mood_turns_mood_queries_mood_query_id",
                        column: x => x.mood_query_id,
                        principalTable: "mood_queries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_mood_turns_mood_query_id_index",
                table: "mood_turns",
                columns: new[] { "mood_query_id", "index" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mood_turns");
        }
    }
}
