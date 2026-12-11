using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Svara.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddChipsNonNegativeCheckConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_UserProfiles_Chips_NonNegative",
                table: "UserProfiles",
                sql: "\"Chips\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_UserProfiles_Chips_NonNegative",
                table: "UserProfiles");
        }
    }
}
