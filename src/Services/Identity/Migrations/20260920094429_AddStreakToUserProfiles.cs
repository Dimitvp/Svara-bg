using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Svara.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddStreakToUserProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "LastStreakClaimDate",
                table: "UserProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StreakDay",
                table: "UserProfiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastStreakClaimDate",
                table: "UserProfiles");

            migrationBuilder.DropColumn(
                name: "StreakDay",
                table: "UserProfiles");
        }
    }
}
