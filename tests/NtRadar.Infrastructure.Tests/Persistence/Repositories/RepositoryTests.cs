using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Infrastructure.Persistence;
using NtRadar.Infrastructure.Persistence.Repositories;

namespace NtRadar.Infrastructure.Tests.Persistence.Repositories;

// Repositórios e unidade de trabalho da T-104 sobre o provedor InMemory do EF Core (sem PostgreSQL)
// Limites do InMemory: não aplica citext, índices únicos, NULLS NOT DISTINCT nem FKs; não traduz SQL.
// Por isso a unicidade (número da NT sem diferenciar maiúsculas, versão por NT) é garantida nos casos de uso,
// e aqui se testa só filtro, ordenação, gravação pelo SaveChanges e o seed das categorias.
public sealed class RepositoryTests : IDisposable
{
    private static readonly DateOnly PublishedOn = new(2026, 10, 1);
    private static readonly Uri PdfUrl = new("https://example.com/nt.pdf");

    private readonly DbContextOptions<NtRadarDbContext> _options;
    private readonly NtRadarDbContext _context;

    public RepositoryTests()
    {
        _options = new DbContextOptionsBuilder<NtRadarDbContext>()
            .UseInMemoryDatabase($"ntradar-{Guid.NewGuid()}")
            .Options;

        _context = new NtRadarDbContext(_options);

        // Cria o banco em memória aplicando o HasData (as 4 categorias da D-09)
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    // Outro contexto sobre o mesmo banco: prova que o dado foi gravado, não só rastreado
    private NtRadarDbContext NewContext() => new(_options);

    private async Task<(TechnicalNote Note, NoteVersion Version)> SeedNoteAsync(string number = "2026.007", string categoryCode = "NFE", string? version = "1.00")
    {
        Category category = await _context.Categories.SingleAsync(c => c.Code == categoryCode);
        TechnicalNote note = TechnicalNote.Create(number, "Nota Técnica " + number, category.Id);
        NoteVersion noteVersion = NoteVersion.Create(note.Id, version, PublishedOn, PdfUrl, null);
        _context.AddRange(note, noteVersion);
        await _context.SaveChangesAsync();
        return (note, noteVersion);
    }

    // ---------- Categorias ----------

    [Fact]
    public async Task CategoryRepository_ListAsync_ReturnsSeededCategoriesOrderedByName()
    {
        IReadOnlyList<Category> categories = await new CategoryRepository(_context).ListAsync();

        Assert.Equal(["CT-e", "MDF-e", "NF-e/NFC-e", "NFS-e Nacional"], categories.Select(c => c.Name));
        Assert.Equal(["CTE", "MDFE", "NFE", "NFSE"], categories.Select(c => c.Code));
    }

    [Fact]
    public async Task CategoryRepository_GetByCodeAsync_FindsSeededCategoryOrNull()
    {
        CategoryRepository repository = new(_context);

        Assert.Equal("NF-e/NFC-e", (await repository.GetByCodeAsync("NFE"))?.Name);
        Assert.Null(await repository.GetByCodeAsync("XYZ"));
    }

    [Fact]
    public async Task CategoryRepository_Add_IsPersistedOnlyBySaveChanges()
    {
        CategoryRepository repository = new(_context);
        repository.Add(Category.Create("BPE", "BP-e"));

        await using (NtRadarDbContext before = NewContext())
        {
            Assert.Null(await new CategoryRepository(before).GetByCodeAsync("BPE"));
        }

        await new UnitOfWork(_context).SaveChangesAsync();

        await using NtRadarDbContext after = NewContext();
        Assert.Equal("BP-e", (await new CategoryRepository(after).GetByCodeAsync("BPE"))?.Name);
    }

    // ---------- Notas Técnicas ----------

    [Fact]
    public async Task TechnicalNoteRepository_AddAndGetByIdAsync_RoundTrips()
    {
        Category nfe = await _context.Categories.SingleAsync(c => c.Code == "NFE");
        TechnicalNote note = TechnicalNote.Create("2026.007", "Título", nfe.Id);
        new TechnicalNoteRepository(_context).Add(note);
        await new UnitOfWork(_context).SaveChangesAsync();

        await using NtRadarDbContext other = NewContext();
        TechnicalNote? found = await new TechnicalNoteRepository(other).GetByIdAsync(note.Id);

        Assert.NotNull(found);
        Assert.Equal("2026.007", found.Number);
        Assert.Equal(nfe.Id, found.CategoryId);
        Assert.Null(await new TechnicalNoteRepository(other).GetByIdAsync(Guid.NewGuid()));
    }

    [Theory]
    [InlineData("NTC 2026.001", true)]
    [InlineData("ntc 2026.001", true)]
    [InlineData("Ntc 2026.001", true)]
    [InlineData("NTC 2026.002", false)]
    public async Task TechnicalNoteRepository_NumberExistsAsync_IgnoresCaseWithinCategory(string number, bool expected)
    {
        await SeedNoteAsync("NTC 2026.001");
        Category nfe = await _context.Categories.SingleAsync(c => c.Code == "NFE");

        Assert.Equal(expected, await new TechnicalNoteRepository(_context).NumberExistsAsync(nfe.Id, number));
    }

    [Fact]
    public async Task TechnicalNoteRepository_NumberExistsAsync_OtherCategory_IsFalse()
    {
        await SeedNoteAsync("2026.007", "NFE");
        Category cte = await _context.Categories.SingleAsync(c => c.Code == "CTE");

        Assert.False(await new TechnicalNoteRepository(_context).NumberExistsAsync(cte.Id, "2026.007"));
    }

    // T-106: em tr-TR "i".ToUpper() vira "İ"; a normalização do valor do cliente precisa ser invariante
    [Fact]
    public async Task TechnicalNoteRepository_NumberExistsAsync_IsCultureSafe()
    {
        await SeedNoteAsync("NTI 2026.001");
        Category nfe = await _context.Categories.SingleAsync(c => c.Code == "NFE");

        System.Globalization.CultureInfo original = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
        try
        {
            Assert.True(await new TechnicalNoteRepository(_context).NumberExistsAsync(nfe.Id, "nti 2026.001"));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    // ---------- Versões ----------

    [Fact]
    public async Task NoteVersionRepository_ListByNoteAsync_ReturnsOnlyThatNotesVersions()
    {
        (TechnicalNote note, NoteVersion first) = await SeedNoteAsync("2026.007");
        await SeedNoteAsync("2026.008");
        NoteVersionRepository repository = new(_context);
        NoteVersion second = NoteVersion.Create(note.Id, "1.10", PublishedOn.AddMonths(1), PdfUrl, null);
        repository.Add(second);
        await new UnitOfWork(_context).SaveChangesAsync();

        await using NtRadarDbContext other = NewContext();
        IReadOnlyList<NoteVersion> versions = await new NoteVersionRepository(other).ListByNoteAsync(note.Id);

        Assert.Equal(new[] { first.Id, second.Id }.Order(), versions.Select(v => v.Id).Order());
        Assert.Equal(first.Id, (await new NoteVersionRepository(other).GetByIdAsync(first.Id))?.Id);
        Assert.Null(await new NoteVersionRepository(other).GetByIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task NoteVersionRepository_ListKnownAsync_ReturnsSnapshotsOfRequestedCategories()
    {
        (TechnicalNote nfeNote, NoteVersion nfeVersion) = await SeedNoteAsync("2026.007", "NFE", "1.00");
        await SeedNoteAsync("2026.001", "CTE", "1.00");

        await using NtRadarDbContext other = NewContext();
        IReadOnlyList<KnownNoteVersion> known = await new NoteVersionRepository(other).ListKnownAsync(["NFE"]);

        KnownNoteVersion single = Assert.Single(known);
        Assert.Equal(
            new KnownNoteVersion("NFE", "2026.007", "1.00", null, PdfUrl, PublishedOn, nfeNote.Id, nfeVersion.Id),
            single);

        // Retrato só de leitura: nada fica rastreado no contexto
        Assert.Empty(other.ChangeTracker.Entries());
    }

    [Fact]
    public async Task NoteVersionRepository_ListKnownAsync_NoCategories_ReturnsEmpty()
    {
        await SeedNoteAsync();

        Assert.Empty(await new NoteVersionRepository(_context).ListKnownAsync([]));
    }

    // ---------- Marcos ----------

    [Fact]
    public async Task MilestoneRepository_ListByVersionsAsync_FiltersByVersion()
    {
        (_, NoteVersion version) = await SeedNoteAsync("2026.007");
        (_, NoteVersion otherVersion) = await SeedNoteAsync("2026.008");
        MilestoneRepository repository = new(_context);
        Milestone milestone = Milestone.Create(version.Id, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "Homologação", null);
        repository.Add(milestone);
        repository.Add(Milestone.Create(otherVersion.Id, new DateOnly(2026, 12, 1), MilestoneType.Production, "Outra NT", null));
        await new UnitOfWork(_context).SaveChangesAsync();

        await using NtRadarDbContext other = NewContext();
        IReadOnlyList<Milestone> found = await new MilestoneRepository(other).ListByVersionsAsync([version.Id]);

        Assert.Equal(milestone.Id, Assert.Single(found).Id);
        Assert.Empty(await new MilestoneRepository(other).ListByVersionsAsync([]));
    }

    [Fact]
    public async Task MilestoneRepository_CorrectionOfLoadedMilestone_IsPersistedBySaveChanges()
    {
        (_, NoteVersion version) = await SeedNoteAsync();
        Milestone milestone = Milestone.Create(version.Id, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "Homologação", "trecho do PDF");
        _context.Add(milestone);
        await _context.SaveChangesAsync();

        await using (NtRadarDbContext editing = NewContext())
        {
            Milestone loaded = (await new MilestoneRepository(editing).GetByIdAsync(milestone.Id))!;
            loaded.Correct(new DateOnly(2026, 12, 15), MilestoneType.Production, "Produção");
            await new UnitOfWork(editing).SaveChangesAsync();
        }

        await using NtRadarDbContext reading = NewContext();
        Milestone saved = (await new MilestoneRepository(reading).GetByIdAsync(milestone.Id))!;
        Assert.Equal(new DateOnly(2026, 12, 15), saved.Date);
        Assert.Equal(MilestoneType.Production, saved.Type);
        Assert.True(saved.IsManuallyCorrected);
        Assert.Equal("trecho do PDF", saved.SourceExcerpt);
    }

    // ---------- Caso de uso ponta a ponta sobre os repositórios reais ----------

    [Fact]
    public async Task TechnicalNoteService_OverEfRepositories_RegistersAndReplacesMilestones()
    {
        TechnicalNoteService service = new(
            new CategoryRepository(_context),
            new TechnicalNoteRepository(_context),
            new NoteVersionRepository(_context),
            new MilestoneRepository(_context),
            new UnitOfWork(_context));

        RegisteredTechnicalNote registered = await service.RegisterAsync(
            new RegisterTechnicalNoteCommand("nfe", "2026.007", "Nota Técnica 2026.007", "1.00", PublishedOn, PdfUrl.ToString()));
        await service.AddMilestoneAsync(new AddMilestoneCommand(registered.NoteVersionId, new DateOnly(2026, 12, 1), MilestoneType.Production, "Produção v1.00"));
        NoteVersionDto newer = await service.AddVersionAsync(
            new AddNoteVersionCommand(registered.TechnicalNoteId, "1.10", PublishedOn.AddMonths(1), "https://example.com/v110.pdf"));
        await service.AddMilestoneAsync(new AddMilestoneCommand(newer.Id, new DateOnly(2027, 3, 1), MilestoneType.Production, "Produção v1.10"));

        IReadOnlyList<MilestoneDto> effective = await service.GetEffectiveMilestonesAsync(registered.TechnicalNoteId);

        Assert.Equal("Produção v1.10", Assert.Single(effective).Description);

        await using NtRadarDbContext other = NewContext();
        Assert.Equal(2, await other.NoteVersions.CountAsync());
        Assert.Equal(2, await other.Milestones.CountAsync());
    }
}
