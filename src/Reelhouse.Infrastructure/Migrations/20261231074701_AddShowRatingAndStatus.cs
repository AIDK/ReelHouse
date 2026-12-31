using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reelhouse.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddShowRatingAndStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "ShowMatches",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "VoteAverage",
                table: "ShowMatches",
                type: "REAL",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Status",
                table: "ShowMatches");

            migrationBuilder.DropColumn(
                name: "VoteAverage",
                table: "ShowMatches");
        }
    }
}
