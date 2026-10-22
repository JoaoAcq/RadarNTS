using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NtRadar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:citext", ",,");

            migrationBuilder.CreateTable(
                name: "category",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_category", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "technical_note",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "citext", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_technical_note", x => x.id);
                    table.ForeignKey(
                        name: "fk_technical_note_category_category_id",
                        column: x => x.category_id,
                        principalTable: "category",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_category",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_category", x => x.id);
                    table.ForeignKey(
                        name: "fk_user_category_category_category_id",
                        column: x => x.category_id,
                        principalTable: "category",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "note_version",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    technical_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<string>(type: "text", nullable: true),
                    published_on = table.Column<DateOnly>(type: "date", nullable: false),
                    pdf_url = table.Column<string>(type: "text", nullable: false),
                    pdf_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                    analysis_status = table.Column<int>(type: "integer", nullable: false),
                    needs_reanalysis = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_note_version", x => x.id);
                    table.ForeignKey(
                        name: "fk_note_version_technical_note_technical_note_id",
                        column: x => x.technical_note_id,
                        principalTable: "technical_note",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tracking",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    technical_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tracking", x => x.id);
                    table.ForeignKey(
                        name: "fk_tracking_technical_note_technical_note_id",
                        column: x => x.technical_note_id,
                        principalTable: "technical_note",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "analysis",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    note_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ai_model = table.Column<string>(type: "text", nullable: false),
                    content = table.Column<string>(type: "jsonb", nullable: false),
                    impact = table.Column<int>(type: "integer", nullable: false),
                    generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_analysis", x => x.id);
                    table.ForeignKey(
                        name: "fk_analysis_note_version_note_version_id",
                        column: x => x.note_version_id,
                        principalTable: "note_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "milestone",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    note_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    type = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    source_excerpt = table.Column<string>(type: "text", nullable: true),
                    is_manually_corrected = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_milestone", x => x.id);
                    table.ForeignKey(
                        name: "fk_milestone_note_version_note_version_id",
                        column: x => x.note_version_id,
                        principalTable: "note_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "annotation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tracking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_annotation", x => x.id);
                    table.ForeignKey(
                        name: "fk_annotation_tracking_tracking_id",
                        column: x => x.tracking_id,
                        principalTable: "tracking",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_analysis_note_version_id",
                table: "analysis",
                column: "note_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_annotation_tracking_id",
                table: "annotation",
                column: "tracking_id");

            migrationBuilder.CreateIndex(
                name: "ix_category_code",
                table: "category",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_milestone_note_version_id",
                table: "milestone",
                column: "note_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_note_version_technical_note_id_version",
                table: "note_version",
                columns: new[] { "technical_note_id", "version" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_technical_note_category_id_number",
                table: "technical_note",
                columns: new[] { "category_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tracking_technical_note_id",
                table: "tracking",
                column: "technical_note_id");

            migrationBuilder.CreateIndex(
                name: "ix_tracking_user_id_technical_note_id",
                table: "tracking",
                columns: new[] { "user_id", "technical_note_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_category_category_id",
                table: "user_category",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_category_user_id_category_id",
                table: "user_category",
                columns: new[] { "user_id", "category_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "analysis");

            migrationBuilder.DropTable(
                name: "annotation");

            migrationBuilder.DropTable(
                name: "milestone");

            migrationBuilder.DropTable(
                name: "user_category");

            migrationBuilder.DropTable(
                name: "tracking");

            migrationBuilder.DropTable(
                name: "note_version");

            migrationBuilder.DropTable(
                name: "technical_note");

            migrationBuilder.DropTable(
                name: "category");
        }
    }
}
