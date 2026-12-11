using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Svara.Chat.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueReportIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_MessageReports_ReporterId_MessageId",
                table: "MessageReports",
                columns: new[] { "ReporterId", "MessageId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MessageReports_ReporterId_MessageId",
                table: "MessageReports");
        }
    }
}
