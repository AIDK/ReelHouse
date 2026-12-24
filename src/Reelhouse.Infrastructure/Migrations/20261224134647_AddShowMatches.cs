using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reelhouse.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddShowMatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Overview",
                table: "MetadataMatches",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ShowMatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LibraryId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ShowKey = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Provider = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    ProviderId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Year = table.Column<int>(type: "INTEGER", nullable: true),
                    Overview = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    ConfirmedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RefreshedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShowMatches", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShowMatches_LibraryId_ShowKey",
                table: "ShowMatches",
                columns: new[] { "LibraryId", "ShowKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShowMatches");

            migrationBuilder.DropColumn(
                name: "Overview",
                table: "MetadataMatches");
        }
    }
}
