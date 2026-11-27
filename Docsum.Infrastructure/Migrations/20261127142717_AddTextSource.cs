using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Docsum.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTextSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TextSource",
                table: "Documents",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Scanned PDFs used to end up Done with empty text (and a misleading "still processing"
            // error). Queue them again so the new OCR fallback can read them.
            // Status: 0 = Uploaded, 2 = Done.
            migrationBuilder.Sql(
                """
                UPDATE "Documents"
                SET "Status" = 0, "Summary" = NULL, "ErrorMessage" = NULL
                WHERE "Status" = 2 AND coalesce("ExtractedText", '') !~ '\S';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TextSource",
                table: "Documents");
        }
    }
}
