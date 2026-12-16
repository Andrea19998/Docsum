using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Docsum.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVisionPending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "VisionPending",
                table: "Documents",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VisionPending",
                table: "Documents");
        }
    }
}
