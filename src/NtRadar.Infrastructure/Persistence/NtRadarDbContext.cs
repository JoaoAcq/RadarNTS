using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NtRadar.Domain.Entities;
using NtRadar.Infrastructure.Identity;
using NtRadar.Infrastructure.Persistence.Entities;

namespace NtRadar.Infrastructure.Persistence;

// Contexto do EF Core do RadarNTS; tabelas e colunas em snake_case (inglês), uma configuração por entidade
// Deriva do IdentityDbContext (T-105): usuários e papéis do ASP.NET Core Identity ficam no mesmo banco e nas mesmas migrations
public sealed class NtRadarDbContext(DbContextOptions<NtRadarDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Category> Categories => Set<Category>();

    public DbSet<TechnicalNote> TechnicalNotes => Set<TechnicalNote>();

    public DbSet<NoteVersion> NoteVersions => Set<NoteVersion>();

    public DbSet<Analysis> Analyses => Set<Analysis>();

    public DbSet<Milestone> Milestones => Set<Milestone>();

    public DbSet<UserCategory> UserCategories => Set<UserCategory>();

    public DbSet<Tracking> Trackings => Set<Tracking>();

    public DbSet<Annotation> Annotations => Set<Annotation>();

    // Execuções da coleta (T-407), gravadas pelo Worker; dado operacional fora do domínio
    public DbSet<CollectionRunEntity> CollectionRuns => Set<CollectionRunEntity>();

    // Versão do esquema do Identity fixa: sem isso ela viria das IdentityOptions do container,
    // e o modelo de design (dotnet-ef, sem container) poderia divergir do modelo em execução.
    // Version1: sem a tabela de passkeys (fora do escopo; login social é a F-001)
    protected override Version SchemaVersion => IdentitySchemaVersions.Version1;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Mapeamento padrão do Identity primeiro; os nomes snake_case abaixo sobrescrevem AspNetUsers, UserNameIndex etc.
        base.OnModelCreating(modelBuilder);

        MapIdentityTables(modelBuilder);

        // citext: número da NT único sem diferenciar maiúsculas (índice único comum sobre a coluna citext)
        modelBuilder.HasPostgresExtension("citext");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NtRadarDbContext).Assembly);

        ApplySnakeCaseNames(modelBuilder.Model);
    }

    // Tabelas do Identity em snake_case com prefixo app_ ("user" é palavra reservada no PostgreSQL)
    private static void MapIdentityTables(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ApplicationUser>().ToTable("app_user");

        // E-mail único também no banco: RequireUniqueEmail só é verificado pelo UserManager (dois cadastros simultâneos passariam)
        modelBuilder.Entity<ApplicationUser>().HasIndex(user => user.NormalizedEmail).IsUnique();
        modelBuilder.Entity<IdentityRole<Guid>>().ToTable("app_role");
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("app_user_role");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("app_user_claim");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("app_user_login");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("app_user_token");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("app_role_claim");
    }

    // Colunas, chaves, FKs e índices em snake_case (domínio e Identity); os nomes das tabelas ficam explícitos em cada configuração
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
