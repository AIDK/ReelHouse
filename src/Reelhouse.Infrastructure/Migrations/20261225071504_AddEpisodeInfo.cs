using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reelhouse.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEpisodeInfo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EpisodeInfos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ShowMatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProviderId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Season = table.Column<int>(type: "INTEGER", nullable: false),
                    Episode = table.Column<int>(type: "INTEGER", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Overview = table.Column<string>(type: "TEXT", maxLength: 1500, nullable: true),
                    AirDate = table.Column<string>(type: "TEXT", maxLength: 10, nullable: true),
                    StillPath = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    StillFileName = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    UpdatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EpisodeInfos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EpisodeInfos_ShowMatches_ShowMatchId",
                        column: x => x.ShowMatchId,
                        principalTable: "ShowMatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EpisodeInfos_ShowMatchId_Season_Episode",
                table: "EpisodeInfos",
                columns: new[] { "ShowMatchId", "Season", "Episode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EpisodeInfos");
        }
    }
}
