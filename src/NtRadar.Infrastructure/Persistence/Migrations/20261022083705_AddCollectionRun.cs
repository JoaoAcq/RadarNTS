using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NtRadar.Infrastructure.Persistence.Migrations
{
    // T-407: tabela collection_run (uma linha por execução da coleta, gravada pelo Worker; lida pela barra superior)
    /// <inheritdoc />
    public partial class AddCollectionRun : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "collection_run",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    outcome = table.Column<int>(type: "integer", nullable: false),
                    full_sweep = table.Column<bool>(type: "boolean", nullable: false),
                    sources = table.Column<int>(type: "integer", nullable: false),
                    failed_sources = table.Column<int>(type: "integer", nullable: false),
                    new_notes = table.Column<int>(type: "integer", nullable: false),
                    new_versions = table.Column<int>(type: "integer", nullable: false),
                    revised = table.Column<int>(type: "integer", nullable: false),
                    failures = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_collection_run", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_collection_run_finished_at",
                table: "collection_run",
                column: "finished_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "collection_run");
        }
    }
}
