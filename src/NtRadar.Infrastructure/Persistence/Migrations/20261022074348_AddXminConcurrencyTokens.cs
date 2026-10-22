using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NtRadar.Infrastructure.Persistence.Migrations
{
    // T-305: token de concorrência xmin em note_version, milestone e analysis.
    // xmin é coluna de sistema do PostgreSQL (existe em toda tabela): não há o que criar nem apagar. O dotnet-ef gerou
    // AddColumn/DropColumn de xmin, removidos à mão (ver ConcurrencyTokenExtensions); a migration existe só para o
    // snapshot registrar o token no modelo. MigrationsScript_NeverTouchesTheXminSystemColumn protege o script.
    /// <inheritdoc />
    public partial class AddXminConcurrencyTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
