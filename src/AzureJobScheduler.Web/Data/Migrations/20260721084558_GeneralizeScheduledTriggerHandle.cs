using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AzureJobScheduler.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class GeneralizeScheduledTriggerHandle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ScheduledMessageSequenceNumber",
                table: "Jobs",
                newName: "ScheduledTriggerId");

            migrationBuilder.AlterColumn<string>(
                name: "ScheduledTriggerId",
                table: "Jobs",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "INTEGER",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<long>(
                name: "ScheduledTriggerId",
                table: "Jobs",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldNullable: true);

            migrationBuilder.RenameColumn(
                name: "ScheduledTriggerId",
                table: "Jobs",
                newName: "ScheduledMessageSequenceNumber");
        }
    }
}
