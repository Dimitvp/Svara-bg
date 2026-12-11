using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Svara.Stats.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlayerStatsCreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // No historical creation date exists for stats rows created before this migration,
            // so backfill them to migration-apply time via NOW() rather than the CLR default
            // (0001-01-01) EF would otherwise use.
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "PlayerStats",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "PlayerStats");
        }
    }
}
