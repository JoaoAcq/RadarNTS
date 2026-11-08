using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using NtRadar.Domain.Entities;
using Annotation = NtRadar.Domain.Entities.Annotation;
using NtRadar.Infrastructure.Identity;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Entities;

namespace NtRadar.Infrastructure.Tests.Persistence;

// Inspeciona o modelo do EF Core sem banco: a connection string não tem credenciais e nada é conectado
public sealed partial class NtRadarDbContextModelTests : IDisposable
{
    private const string CredentialLessConnectionString = "Host=localhost;Database=ntradar_model_tests";

    private readonly NtRadarDbContext _context;
    private readonly IModel _model;

    public NtRadarDbContextModelTests()
    {
        DbContextOptions<NtRadarDbContext> options = new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseNpgsql(CredentialLessConnectionString)
            .Options;

        _context = new NtRadarDbContext(options);

        // Modelo de design (completo, com as anotações relacionais usadas pelas migrations)
        _model = _context.GetService<IDesignTimeModel>().Model;
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [Theory]
    [InlineData(typeof(Category), "category")]
    [InlineData(typeof(TechnicalNote), "technical_note")]
    [InlineData(typeof(NoteVersion), "note_version")]
    [InlineData(typeof(Analysis), "analysis")]
    [InlineData(typeof(Milestone), "milestone")]
    [InlineData(typeof(UserCategory), "user_category")]
    [InlineData(typeof(Tracking), "tracking")]
    [InlineData(typeof(Annotation), "annotation")]
    public void Entity_IsMappedToSnakeCaseTable(Type entityType, string expectedTable)
    {
        IEntityType entity = GetEntity(entityType);

        Assert.Equal(expectedTable, entity.GetTableName());
    }

    // Entidades do domínio (T-101); a contagem total não é fixa porque o Identity acrescenta as suas tabelas (T-105)
    private static readonly Type[] DomainEntities =
    [
        typeof(Category), typeof(TechnicalNote), typeof(NoteVersion), typeof(Analysis),
        typeof(Milestone), typeof(UserCategory), typeof(Tracking), typeof(Annotation),
    ];

    [Fact]
    public void Model_MapsAllDomainEntities()
    {
        Assert.All(DomainEntities, type => Assert.NotNull(_model.FindEntityType(type)));
    }

    // T-105: tabelas do ASP.NET Core Identity no mesmo banco, em snake_case com prefixo app_ ("user" é reservado no PostgreSQL)
    [Theory]
    [InlineData(typeof(ApplicationUser), "app_user")]
    [InlineData(typeof(IdentityRole<Guid>), "app_role")]
    [InlineData(typeof(IdentityUserRole<Guid>), "app_user_role")]
    [InlineData(typeof(IdentityUserClaim<Guid>), "app_user_claim")]
    [InlineData(typeof(IdentityUserLogin<Guid>), "app_user_login")]
    [InlineData(typeof(IdentityUserToken<Guid>), "app_user_token")]
    [InlineData(typeof(IdentityRoleClaim<Guid>), "app_role_claim")]
    public void IdentityEntity_IsMappedToSnakeCaseTable(Type entityType, string expectedTable)
    {
        Assert.Equal(expectedTable, GetEntity(entityType).GetTableName());
    }

    [Fact]
    public void Model_HasOnlyDomainAndIdentityTables()
    {
        string[] expected =
        [
            "analysis", "annotation", "app_role", "app_role_claim", "app_user", "app_user_claim",
            "app_user_login", "app_user_role", "app_user_token", "category", "collection_run", "milestone",
            "note_version", "technical_note", "tracking", "user_category",
        ];

        Assert.Equal(expected, _model.GetEntityTypes().Select(entity => entity.GetTableName()!).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(typeof(ApplicationUser))]
    [InlineData(typeof(IdentityRole<Guid>))]
    public void IdentityUserAndRole_HaveGuidKey(Type entityType)
    {
        IProperty id = Assert.Single(GetEntity(entityType).FindPrimaryKey()!.Properties);

        Assert.Equal("id", id.GetColumnName());
        Assert.Equal(typeof(Guid), id.ClrType);
        Assert.Equal("uuid", id.GetColumnType());
    }

    [Theory]
    [InlineData(typeof(ApplicationUser), nameof(ApplicationUser.NormalizedUserName), "normalized_user_name")]
    [InlineData(typeof(ApplicationUser), nameof(ApplicationUser.PasswordHash), "password_hash")]
    [InlineData(typeof(ApplicationUser), nameof(ApplicationUser.TwoFactorEnabled), "two_factor_enabled")]
    [InlineData(typeof(IdentityUserLogin<Guid>), nameof(IdentityUserLogin<Guid>.LoginProvider), "login_provider")]
    public void IdentityProperty_IsMappedToSnakeCaseColumn(Type entityType, string propertyName, string expectedColumn)
    {
        Assert.Equal(expectedColumn, GetProperty(entityType, propertyName).GetColumnName());
    }

    // Chaves, FKs e índices do Identity também passam pela rotina de nomes (sem AspNetUsers/UserNameIndex/PK_...)
    [Fact]
    public void AllConstraintsAndIndexes_AreSnakeCaseWithPrefix()
    {
        foreach (IEntityType entity in _model.GetEntityTypes())
        {
            foreach (IKey key in entity.GetKeys())
            {
                Assert.Matches(ConstraintName(), key.GetName()!);
            }

            foreach (IForeignKey foreignKey in entity.GetForeignKeys())
            {
                Assert.Matches(ConstraintName(), foreignKey.GetConstraintName()!);
            }

            foreach (IIndex index in entity.GetIndexes())
            {
                Assert.Matches(ConstraintName(), index.GetDatabaseName()!);
            }
        }
    }

    [Fact]
    public void IdentityUser_HasSnakeCaseUniqueUserNameIndex()
    {
        IIndex index = GetIndex(typeof(ApplicationUser), nameof(ApplicationUser.NormalizedUserName));

        Assert.True(index.IsUnique);
        Assert.Equal("ix_app_user_normalized_user_name", index.GetDatabaseName());
        Assert.Equal("pk_app_user", GetEntity(typeof(ApplicationUser)).FindPrimaryKey()!.GetName());
    }

    // Review da T-105: RequireUniqueEmail só é checado pelo UserManager; o índice único garante no banco (cadastros simultâneos)
    [Fact]
    public void IdentityUser_HasSnakeCaseUniqueEmailIndex()
    {
        IIndex index = GetIndex(typeof(ApplicationUser), nameof(ApplicationUser.NormalizedEmail));

        Assert.True(index.IsUnique);
        Assert.Equal("ix_app_user_normalized_email", index.GetDatabaseName());
    }

    [Fact]
    public void AllColumns_AreSnakeCase()
    {
        foreach (IEntityType entity in _model.GetEntityTypes())
        {
            StoreObjectIdentifier table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());

            foreach (IProperty property in entity.GetProperties())
            {
                string? column = property.GetColumnName(table);
                Assert.True(column is not null && SnakeCase().IsMatch(column), $"{entity.ClrType.Name}.{property.Name} -> '{column}'");
            }
        }
    }

    [Theory]
    [InlineData(typeof(TechnicalNote), nameof(TechnicalNote.CategoryId), "category_id")]
    [InlineData(typeof(NoteVersion), nameof(NoteVersion.PdfSha256), "pdf_sha256")]
    [InlineData(typeof(NoteVersion), nameof(NoteVersion.NeedsReanalysis), "needs_reanalysis")]
    [InlineData(typeof(NoteVersion), nameof(NoteVersion.AnalysisStartedAt), "analysis_started_at")]
    [InlineData(typeof(NoteVersion), nameof(NoteVersion.AnalysisAttempts), "analysis_attempts")]
    [InlineData(typeof(NoteVersion), nameof(NoteVersion.RequiresMilestoneReview), "requires_milestone_review")]
    [InlineData(typeof(Milestone), nameof(Milestone.SourcePage), "source_page")]
    [InlineData(typeof(Analysis), nameof(Analysis.AiModel), "ai_model")]
    [InlineData(typeof(Milestone), nameof(Milestone.SourceExcerpt), "source_excerpt")]
    public void Property_IsMappedToExpectedColumn(Type entityType, string propertyName, string expectedColumn)
    {
        IProperty property = GetProperty(entityType, propertyName);

        Assert.Equal(expectedColumn, property.GetColumnName());
    }

    [Fact]
    public void AnalysisContent_IsJsonb()
    {
        IProperty content = GetProperty(typeof(Analysis), nameof(Analysis.Content));

        Assert.Equal("jsonb", content.GetColumnType());
        Assert.False(content.IsNullable);
    }

    [Theory]
    [InlineData(typeof(NoteVersion), nameof(NoteVersion.AnalysisStatus))]
    [InlineData(typeof(Analysis), nameof(Analysis.Impact))]
    [InlineData(typeof(Milestone), nameof(Milestone.Type))]
    [InlineData(typeof(Tracking), nameof(Tracking.Status))]
    public void Enum_IsStoredAsInteger(Type entityType, string propertyName)
    {
        IProperty property = GetProperty(entityType, propertyName);

        Assert.Equal("integer", property.GetColumnType());
        Assert.Equal(typeof(int), property.GetTypeMapping().Converter?.ProviderClrType ?? property.GetTypeMapping().ClrType);
    }

    [Fact]
    public void Id_IsGeneratedByTheDomain()
    {
        // Só as entidades do domínio: as do Identity têm chaves compostas ou geradas pelo próprio Identity
        foreach (IEntityType entity in DomainEntities.Select(GetEntity))
        {
            IKey primaryKey = entity.FindPrimaryKey()!;
            IProperty id = Assert.Single(primaryKey.Properties);

            Assert.Equal("Id", id.Name);
            Assert.Equal(typeof(Guid), id.ClrType);
            Assert.Equal(ValueGenerated.Never, id.ValueGenerated);
        }
    }

    [Fact]
    public void TechnicalNote_HasCaseInsensitiveUniqueNumberPerCategory()
    {
        IIndex index = GetIndex(typeof(TechnicalNote), nameof(TechnicalNote.CategoryId), nameof(TechnicalNote.Number));

        Assert.True(index.IsUnique);
        // citext compara sem diferenciar maiúsculas, inclusive no índice único
        Assert.Equal("citext", GetProperty(typeof(TechnicalNote), nameof(TechnicalNote.Number)).GetColumnType());
        Assert.Contains(_model.GetPostgresExtensions(), extension => extension.Name == "citext");
    }

    [Fact]
    public void NoteVersion_HasUniqueVersionPerNote_WithNullsNotDistinct()
    {
        IIndex index = GetIndex(typeof(NoteVersion), nameof(NoteVersion.TechnicalNoteId), nameof(NoteVersion.Version));

        Assert.True(index.IsUnique);
        // NT sem versão (Version nula) só pode ter uma linha: NULL conta como valor repetido
        Assert.False(index.GetAreNullsDistinct() ?? true);
    }

    [Fact]
    public void Category_HasUniqueCode()
    {
        Assert.True(GetIndex(typeof(Category), nameof(Category.Code)).IsUnique);
    }

    // T-104: as 4 categorias da D-09 entram pela migration (HasData), com Id fixo
    [Fact]
    public void Category_SeedsTheFourCategoriesOfD09()
    {
        Dictionary<string, string> seeded = GetEntity(typeof(Category)).GetSeedData()
            .ToDictionary(row => (string)row[nameof(Category.Code)]!, row => (string)row[nameof(Category.Name)]!);

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["NFE"] = "NF-e/NFC-e",
                ["CTE"] = "CT-e",
                ["MDFE"] = "MDF-e",
                ["NFSE"] = "NFS-e Nacional",
            },
            seeded);
        Assert.All(GetEntity(typeof(Category)).GetSeedData(), row => Assert.NotEqual(Guid.Empty, (Guid)row[nameof(Category.Id)]!));
    }

    [Fact]
    public void UserCategory_IsUniquePerUserAndCategory()
    {
        Assert.True(GetIndex(typeof(UserCategory), nameof(UserCategory.UserId), nameof(UserCategory.CategoryId)).IsUnique);
    }

    [Fact]
    public void Tracking_IsUniquePerUserAndNote()
    {
        Assert.True(GetIndex(typeof(Tracking), nameof(Tracking.UserId), nameof(Tracking.TechnicalNoteId)).IsUnique);
    }

    [Theory]
    [InlineData(typeof(TechnicalNote), nameof(TechnicalNote.CategoryId), typeof(Category), DeleteBehavior.Restrict)]
    [InlineData(typeof(NoteVersion), nameof(NoteVersion.TechnicalNoteId), typeof(TechnicalNote), DeleteBehavior.Restrict)]
    [InlineData(typeof(Analysis), nameof(Analysis.NoteVersionId), typeof(NoteVersion), DeleteBehavior.Restrict)]
    [InlineData(typeof(Milestone), nameof(Milestone.NoteVersionId), typeof(NoteVersion), DeleteBehavior.Restrict)]
    [InlineData(typeof(Tracking), nameof(Tracking.TechnicalNoteId), typeof(TechnicalNote), DeleteBehavior.Restrict)]
    [InlineData(typeof(UserCategory), nameof(UserCategory.CategoryId), typeof(Category), DeleteBehavior.Cascade)]
    [InlineData(typeof(Annotation), nameof(Annotation.TrackingId), typeof(Tracking), DeleteBehavior.Cascade)]
    // T-105: dados por usuário; excluir o usuário (ex.: pedido de exclusão de conta) remove Perfil, acompanhamentos e anotações
    [InlineData(typeof(UserCategory), nameof(UserCategory.UserId), typeof(ApplicationUser), DeleteBehavior.Cascade)]
    [InlineData(typeof(Tracking), nameof(Tracking.UserId), typeof(ApplicationUser), DeleteBehavior.Cascade)]
    public void ForeignKey_HasExpectedDeleteBehavior(Type dependent, string foreignKeyProperty, Type principal, DeleteBehavior expected)
    {
        IForeignKey foreignKey = Assert.Single(
            GetEntity(dependent).GetForeignKeys(),
            fk => fk.Properties.Count == 1 && fk.Properties[0].Name == foreignKeyProperty);

        Assert.Equal(principal, foreignKey.PrincipalEntityType.ClrType);
        Assert.Equal(expected, foreignKey.DeleteBehavior);
    }

    [Theory]
    [InlineData(typeof(Analysis), nameof(Analysis.GeneratedAt))]
    [InlineData(typeof(Annotation), nameof(Annotation.CreatedAt))]
    public void Timestamps_AreTimestampWithTimeZone(Type entityType, string propertyName)
    {
        Assert.Equal("timestamp with time zone", GetProperty(entityType, propertyName).GetColumnType());
    }

    // T-104 (pendência da T-103): sem converter, o EF traduz .Date/.Year nas consultas; o UTC é garantido no domínio
    [Theory]
    [InlineData(typeof(Analysis), nameof(Analysis.GeneratedAt))]
    [InlineData(typeof(Annotation), nameof(Annotation.CreatedAt))]
    public void Timestamps_HaveNoValueConverter(Type entityType, string propertyName)
    {
        Assert.Null(GetProperty(entityType, propertyName).GetValueConverter());
    }

    // T-305: concorrência otimista pela coluna de sistema xmin do PostgreSQL (tipo xid), como token de concorrência
    // gerado pelo banco a cada gravação: a segunda de duas gravações sobre a mesma leitura é recusada
    [Theory]
    [InlineData(typeof(Analysis))]
    [InlineData(typeof(NoteVersion))]
    [InlineData(typeof(Milestone))]
    public void ConcurrencyToken_IsTheXminSystemColumn(Type entityType)
    {
        IProperty token = Assert.Single(GetEntity(entityType).GetProperties(), property => property.IsConcurrencyToken);

        Assert.True(token.IsShadowProperty());
        Assert.Equal(typeof(uint), token.ClrType);
        Assert.Equal("xmin", token.GetColumnName());
        Assert.Equal("xid", token.GetColumnType());
        Assert.Equal(ValueGenerated.OnAddOrUpdate, token.ValueGenerated);
    }

    // Só as três entidades da T-305 têm token (as demais não sofrem gravação concorrente relevante)
    [Fact]
    public void ConcurrencyToken_OnlyOnAnalysisNoteVersionAndMilestone()
    {
        HashSet<Type> withToken = [.. DomainEntities.Where(type => GetEntity(type).GetProperties().Any(property => property.IsConcurrencyToken))];

        Assert.Equal(new HashSet<Type> { typeof(Analysis), typeof(NoteVersion), typeof(Milestone) }, withToken);
    }

    // xmin é coluna de sistema: o script das migrations nunca pode tentar criá-la ou apagá-la
    [Fact]
    public void MigrationsScript_NeverTouchesTheXminSystemColumn()
    {
        string script = _context.GetService<IMigrator>().GenerateScript();

        // xmin: o identificador da coluna, não o nome da migration (AddXminConcurrencyTokens)
        Assert.DoesNotMatch(new Regex(@"xmin", RegexOptions.IgnoreCase), script);
    }

    [Fact]
    public void Migrations_AreInSyncWithTheModel()
    {
        // Compara o snapshot da última migration com o modelo atual (sem conectar no banco)
        Assert.NotEmpty(_context.Database.GetMigrations());
        Assert.False(_context.Database.HasPendingModelChanges());
    }

    // T-407: execuções da coleta (dado operacional, fora do domínio), instantes em timestamptz e resultado como inteiro
    [Fact]
    public void CollectionRun_IsMappedWithUtcTimestampsIntegerOutcomeAndFinishedAtIndex()
    {
        IEntityType entity = GetEntity(typeof(CollectionRunEntity));

        Assert.Equal("collection_run", entity.GetTableName());
        Assert.Equal("timestamp with time zone", GetProperty(typeof(CollectionRunEntity), nameof(CollectionRunEntity.StartedAt)).GetColumnType());
        Assert.Equal("finished_at", GetProperty(typeof(CollectionRunEntity), nameof(CollectionRunEntity.FinishedAt)).GetColumnName());
        Assert.Equal(typeof(int), GetProperty(typeof(CollectionRunEntity), nameof(CollectionRunEntity.Outcome)).GetProviderClrType());
        Assert.Equal(ValueGenerated.Never, GetProperty(typeof(CollectionRunEntity), nameof(CollectionRunEntity.Id)).ValueGenerated);
        Assert.Equal("ix_collection_run_finished_at", GetIndex(typeof(CollectionRunEntity), nameof(CollectionRunEntity.FinishedAt)).GetDatabaseName());
    }

    private IEntityType GetEntity(Type clrType)
    {
        IEntityType? entity = _model.FindEntityType(clrType);
        Assert.True(entity is not null, $"{clrType.Name} não está mapeada.");
        return entity;
    }

    private IProperty GetProperty(Type entityType, string propertyName)
    {
        IProperty? property = GetEntity(entityType).FindProperty(propertyName);
        Assert.True(property is not null, $"{entityType.Name}.{propertyName} não está mapeada.");
        return property;
    }

    private IIndex GetIndex(Type entityType, params string[] propertyNames)
    {
        IEntityType entity = GetEntity(entityType);
        IIndex? index = entity.GetIndexes()
            .SingleOrDefault(candidate => candidate.Properties.Select(p => p.Name).SequenceEqual(propertyNames));
        Assert.True(index is not null, $"Índice ({string.Join(", ", propertyNames)}) não existe em {entityType.Name}.");
        return index;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex SnakeCase();

    [GeneratedRegex("^(pk|ak|fk|ix)_[a-z0-9_]+$")]
    private static partial Regex ConstraintName();
}
