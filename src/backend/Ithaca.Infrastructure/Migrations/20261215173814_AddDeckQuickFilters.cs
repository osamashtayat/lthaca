using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ithaca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDeckQuickFilters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "filter_decade",
                table: "decks",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "filter_genre",
                table: "decks",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "filter_language",
                table: "decks",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "filter_max_runtime",
                table: "decks",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "filter_decade",
                table: "decks");

            migrationBuilder.DropColumn(
                name: "filter_genre",
                table: "decks");

            migrationBuilder.DropColumn(
                name: "filter_language",
                table: "decks");

            migrationBuilder.DropColumn(
                name: "filter_max_runtime",
                table: "decks");
        }
    }
}
