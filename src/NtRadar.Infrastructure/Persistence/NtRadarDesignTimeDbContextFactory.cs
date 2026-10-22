using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NtRadar.Infrastructure.Persistence;

// Usada só pelo dotnet-ef (migrations add/script/database update) com --project src/NtRadar.Infrastructure
// Lê a variável de ambiente ConnectionStrings__Default; sem ela, usa um placeholder sem credenciais,
// suficiente para gerar migrations e scripts (que não conectam no banco)
public sealed class NtRadarDesignTimeDbContextFactory : IDesignTimeDbContextFactory<NtRadarDbContext>
{
    private const string PlaceholderConnectionString = "Host=localhost;Database=ntradar";

    public NtRadarDbContext CreateDbContext(string[] args)
    {
        string connectionString = Environment.GetEnvironmentVariable($"ConnectionStrings__{PersistenceServiceCollectionExtensions.ConnectionStringName}")
            ?? PlaceholderConnectionString;

        DbContextOptions<NtRadarDbContext> options = new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new NtRadarDbContext(options);
    }
}
