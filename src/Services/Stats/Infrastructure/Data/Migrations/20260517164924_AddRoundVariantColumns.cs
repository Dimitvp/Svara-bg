using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Svara.Stats.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRoundVariantColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ThreeSevensVariant",
                table: "RoundRecords",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "TwoSevensEnabled",
                table: "RoundRecords",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ThreeSevensVariant",
                table: "RoundRecords");

            migrationBuilder.DropColumn(
                name: "TwoSevensEnabled",
                table: "RoundRecords");
        }
    }
}
