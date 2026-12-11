using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Svara.Admin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBotTableSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BotTableSettings",
                columns: table => new
                {
                    TableName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Capacity = table.Column<int>(type: "integer", nullable: false),
                    MaxBots = table.Column<int>(type: "integer", nullable: false),
                    HumansSeated = table.Column<int>(type: "integer", nullable: false),
                    BotsSeated = table.Column<int>(type: "integer", nullable: false),
                    LastReportAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LimitChangedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LimitChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BotTableSettings", x => x.TableName);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BotTableSettings");
        }
    }
}
