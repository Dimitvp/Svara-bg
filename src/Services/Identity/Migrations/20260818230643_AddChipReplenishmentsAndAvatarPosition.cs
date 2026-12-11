using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Svara.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddChipReplenishmentsAndAvatarPosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AvatarOffsetX",
                table: "UserProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AvatarOffsetY",
                table: "UserProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AvatarZoom",
                table: "UserProfiles",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ChipReplenishments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    AmountAdded = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    BalanceBefore = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TriggeredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChipReplenishments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChipReplenishments_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChipReplenishments_UserId",
                table: "ChipReplenishments",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ChipReplenishments_UserId_TriggeredAt",
                table: "ChipReplenishments",
                columns: new[] { "UserId", "TriggeredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChipReplenishments");

            migrationBuilder.DropColumn(
                name: "AvatarOffsetX",
                table: "UserProfiles");

            migrationBuilder.DropColumn(
                name: "AvatarOffsetY",
                table: "UserProfiles");

            migrationBuilder.DropColumn(
                name: "AvatarZoom",
                table: "UserProfiles");
        }
    }
}
