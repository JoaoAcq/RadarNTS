using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence;

// Contexto do EF Core do RadarNTS; tabelas e colunas em snake_case (inglês), uma configuração por entidade
public sealed class NtRadarDbContext(DbContextOptions<NtRadarDbContext> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();

    public DbSet<TechnicalNote> TechnicalNotes => Set<TechnicalNote>();

    public DbSet<NoteVersion> NoteVersions => Set<NoteVersion>();

    public DbSet<Analysis> Analyses => Set<Analysis>();

    public DbSet<Milestone> Milestones => Set<Milestone>();

    public DbSet<UserCategory> UserCategories => Set<UserCategory>();

    public DbSet<Tracking> Trackings => Set<Tracking>();

    public DbSet<Annotation> Annotations => Set<Annotation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // citext: número da NT único sem diferenciar maiúsculas (índice único comum sobre a coluna citext)
        modelBuilder.HasPostgresExtension("citext");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NtRadarDbContext).Assembly);

        ApplySnakeCaseNames(modelBuilder.Model);
    }

    // Colunas, chaves, FKs e índices em snake_case; os nomes das tabelas ficam explícitos em cada configuração
    private static void ApplySnakeCaseNames(IMutableModel model)
    {
        foreach (IMutableEntityType entity in model.GetEntityTypes())
        {
            string table = entity.GetTableName()!;

            foreach (IMutableProperty property in entity.GetProperties())
            {
                property.SetColumnName(SnakeCaseNaming.ToSnakeCase(property.Name));
            }

            foreach (IMutableKey key in entity.GetKeys())
            {
                key.SetName(key.IsPrimaryKey() ? $"pk_{table}" : $"ak_{table}_{Columns(key.Properties)}");
            }

            foreach (IMutableForeignKey foreignKey in entity.GetForeignKeys())
            {
                string principalTable = foreignKey.PrincipalEntityType.GetTableName()!;
                foreignKey.SetConstraintName($"fk_{table}_{principalTable}_{Columns(foreignKey.Properties)}");
            }

            foreach (IMutableIndex index in entity.GetIndexes())
            {
                index.SetDatabaseName($"ix_{table}_{Columns(index.Properties)}");
            }
        }
    }

    private static string Columns(IEnumerable<IReadOnlyProperty> properties)
    {
        return string.Join("_", properties.Select(property => SnakeCaseNaming.ToSnakeCase(property.Name)));
    }
}
