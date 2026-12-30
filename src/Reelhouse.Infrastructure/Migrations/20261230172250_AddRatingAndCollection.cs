using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reelhouse.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRatingAndCollection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CollectionId",
                table: "MetadataMatches",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CollectionName",
                table: "MetadataMatches",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "VoteAverage",
                table: "MetadataMatches",
                type: "REAL",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CollectionId",
                table: "MetadataMatches");

            migrationBuilder.DropColumn(
                name: "CollectionName",
                table: "MetadataMatches");

            migrationBuilder.DropColumn(
                name: "VoteAverage",
                table: "MetadataMatches");
        }
    }
}
