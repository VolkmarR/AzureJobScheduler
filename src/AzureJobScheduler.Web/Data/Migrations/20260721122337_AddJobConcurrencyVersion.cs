using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AzureJobScheduler.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddJobConcurrencyVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ConcurrencyVersion",
                table: "Jobs",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConcurrencyVersion",
                table: "Jobs");
        }
    }
}
