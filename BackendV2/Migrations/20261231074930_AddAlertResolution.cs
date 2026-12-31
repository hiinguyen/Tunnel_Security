using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendV2.Migrations
{
    /// <inheritdoc />
    public partial class AddAlertResolution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Conclusion",
                table: "Alerts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResolutionNote",
                table: "Alerts",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Conclusion",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "ResolutionNote",
                table: "Alerts");
        }
    }
}
