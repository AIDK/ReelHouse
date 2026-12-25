using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reelhouse.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGenres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Genres",
                table: "ShowMatches",
                type: "TEXT",
                maxLength: 520,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Genres",
                table: "MetadataMatches",
                type: "TEXT",
                maxLength: 520,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Genres",
                table: "ShowMatches");

            migrationBuilder.DropColumn(
                name: "Genres",
                table: "MetadataMatches");
        }
    }
}
