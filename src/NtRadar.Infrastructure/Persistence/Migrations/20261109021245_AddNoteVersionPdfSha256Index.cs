using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NtRadar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNoteVersionPdfSha256Index : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_note_version_pdf_sha256",
                table: "note_version",
                column: "pdf_sha256");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_note_version_pdf_sha256",
                table: "note_version");
        }
    }
}
