using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace NtRadar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeedCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "category",
                columns: new[] { "id", "code", "name" },
                values: new object[,]
                {
                    { new Guid("019a0000-0000-7000-8000-000000000001"), "NFE", "NF-e/NFC-e" },
                    { new Guid("019a0000-0000-7000-8000-000000000002"), "CTE", "CT-e" },
                    { new Guid("019a0000-0000-7000-8000-000000000003"), "MDFE", "MDF-e" },
                    { new Guid("019a0000-0000-7000-8000-000000000004"), "NFSE", "NFS-e Nacional" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "category",
                keyColumn: "id",
                keyValue: new Guid("019a0000-0000-7000-8000-000000000001"));

            migrationBuilder.DeleteData(
                table: "category",
                keyColumn: "id",
                keyValue: new Guid("019a0000-0000-7000-8000-000000000002"));

            migrationBuilder.DeleteData(
                table: "category",
                keyColumn: "id",
                keyValue: new Guid("019a0000-0000-7000-8000-000000000003"));

            migrationBuilder.DeleteData(
                table: "category",
                keyColumn: "id",
                keyValue: new Guid("019a0000-0000-7000-8000-000000000004"));
        }
    }
}
