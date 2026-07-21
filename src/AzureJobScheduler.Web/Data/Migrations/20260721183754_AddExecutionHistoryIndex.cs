using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AzureJobScheduler.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExecutionHistoryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_JobExecutions_ExecutedAtUtc_Id",
                table: "JobExecutions",
                columns: new[] { "ExecutedAtUtc", "Id" },
                descending: new bool[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JobExecutions_ExecutedAtUtc_Id",
                table: "JobExecutions");
        }
    }
}
