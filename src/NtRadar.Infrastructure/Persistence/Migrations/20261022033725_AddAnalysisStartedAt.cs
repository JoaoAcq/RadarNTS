using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NtRadar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAnalysisStartedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "analysis_started_at",
                table: "note_version",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "analysis_started_at",
                table: "note_version");
        }
    }
}
