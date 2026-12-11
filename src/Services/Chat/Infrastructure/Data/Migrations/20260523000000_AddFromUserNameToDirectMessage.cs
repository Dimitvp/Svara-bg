using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Svara.Chat.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFromUserNameToDirectMessage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FromUserName",
                table: "DirectMessages",
                type: "text",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FromUserName",
                table: "DirectMessages");
        }
    }
}
