using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Svara.Stats.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlayerStats",
                columns: table => new
                {
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    TotalRounds = table.Column<int>(type: "integer", nullable: false),
                    TotalWins = table.Column<int>(type: "integer", nullable: false),
                    TotalFolds = table.Column<int>(type: "integer", nullable: false),
                    TotalLightBets = table.Column<int>(type: "integer", nullable: false),
                    TotalSvarkas = table.Column<int>(type: "integer", nullable: false),
                    TotalChipsIn = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    TotalChipsOut = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    NetChips = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    BestCombination = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    LastPlayedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerStats", x => x.PlayerId);
                });

            migrationBuilder.CreateTable(
                name: "ProcessedEvents",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcessedEvents", x => x.EventId);
                });

            migrationBuilder.CreateTable(
                name: "RoundRecords",
                columns: table => new
                {
                    RoundId = table.Column<Guid>(type: "uuid", nullable: false),
                    TableId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PotSize = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    WasSvarka = table.Column<bool>(type: "boolean", nullable: false),
                    SvarkaChainLength = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoundRecords", x => x.RoundId);
                });

            migrationBuilder.CreateTable(
                name: "RoundParticipants",
                columns: table => new
                {
                    RoundId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChipsIn = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    ChipsOut = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    NetChips = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Folded = table.Column<bool>(type: "boolean", nullable: false),
                    WentLight = table.Column<bool>(type: "boolean", nullable: false),
                    Combination = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoundParticipants", x => new { x.RoundId, x.PlayerId });
                    table.ForeignKey(
                        name: "FK_RoundParticipants_PlayerStats_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "PlayerStats",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RoundParticipants_RoundRecords_RoundId",
                        column: x => x.RoundId,
                        principalTable: "RoundRecords",
                        principalColumn: "RoundId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerStats_NetChips",
                table: "PlayerStats",
                column: "NetChips",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_RoundParticipants_PlayerId",
                table: "RoundParticipants",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_RoundRecords_OccurredAt",
                table: "RoundRecords",
                column: "OccurredAt",
                descending: new bool[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProcessedEvents");

            migrationBuilder.DropTable(
                name: "RoundParticipants");

            migrationBuilder.DropTable(
                name: "PlayerStats");

            migrationBuilder.DropTable(
                name: "RoundRecords");
        }
    }
}
