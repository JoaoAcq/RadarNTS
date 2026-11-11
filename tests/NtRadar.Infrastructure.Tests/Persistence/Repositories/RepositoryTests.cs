using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Application.Interfaces;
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

    // ---------- Análise (T-303) ----------

    [Fact]
    public async Task NoteVersionRepository_ListPendingAnalysisAsync_ReturnsPendingVersionsMostRecentFirstUpToTheLimit()
    {
        (TechnicalNote note, NoteVersion oldest) = await SeedNoteAsync("2026.007", "NFE", "1.00");
        NoteVersion newest = NoteVersion.Create(note.Id, "1.20", PublishedOn.AddMonths(2), PdfUrl, null);
        NoteVersion middle = NoteVersion.Create(note.Id, "1.10", PublishedOn.AddMonths(1), PdfUrl, null);
        NoteVersion completed = NoteVersion.Create(note.Id, "1.30", PublishedOn.AddMonths(3), PdfUrl, null);
        completed.StartAnalysis(DateTimeOffset.UtcNow);
        completed.CompleteAnalysis();
        _context.AddRange(newest, middle, completed);
        await _context.SaveChangesAsync();

        await using NtRadarDbContext other = NewContext();
        NoteVersionRepository repository = new(other);
        IReadOnlyList<PendingAnalysis> pending = await repository.ListPendingAnalysisAsync(2);

        Assert.Equal([newest.Id, middle.Id], pending.Select(p => p.NoteVersionId));
        Assert.Equal(new PendingAnalysis(newest.Id, "NFE", "2026.007", "Nota Técnica 2026.007", "1.20", PdfUrl), pending[0]);
        Assert.Equal(3, (await repository.ListPendingAnalysisAsync(10)).Count);
        Assert.DoesNotContain(oldest.Id, pending.Select(p => p.NoteVersionId));

        // Retrato só de leitura: nada fica rastreado no contexto
        Assert.Empty(other.ChangeTracker.Entries());
    }

    [Fact]
    public async Task NoteVersionRepository_ListPendingAnalysisAsync_PutsVersionsWithFewerAttemptsFirst()
    {
        (TechnicalNote note, NoteVersion retried) = await SeedNoteAsync("2026.007", "NFE", "1.00");
        retried.StartAnalysis(DateTimeOffset.UtcNow);
        retried.ResetAnalysis();
        NoteVersion older = NoteVersion.Create(note.Id, "0.90", PublishedOn.AddMonths(-6), PdfUrl, null);
        _context.Add(older);
        await _context.SaveChangesAsync();

        await using NtRadarDbContext other = NewContext();
        IReadOnlyList<PendingAnalysis> pending = await new NoteVersionRepository(other).ListPendingAnalysisAsync(10);

        Assert.Equal([older.Id, retried.Id], pending.Select(p => p.NoteVersionId));
    }

    [Fact]
    public async Task NoteVersionAndMilestone_ReviewStateAttemptsAndSourcePage_RoundTrip()
    {
        (_, NoteVersion version) = await SeedNoteAsync();
        version.StartAnalysis(DateTimeOffset.UtcNow);
        version.CompleteAnalysis(requiresMilestoneReview: true);
        Milestone milestone = Milestone.Create(version.Id, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "Homologação", "trecho", sourcePage: 4);
        _context.Add(milestone);
        await _context.SaveChangesAsync();

        await using NtRadarDbContext reading = NewContext();
        NoteVersion savedVersion = await reading.NoteVersions.SingleAsync(v => v.Id == version.Id);
        Assert.True(savedVersion.RequiresMilestoneReview);
        Assert.Equal(0, savedVersion.AnalysisAttempts);
        Assert.Equal(4, (await reading.Milestones.SingleAsync()).SourcePage);
    }

    [Fact]
    public async Task NoteVersionRepository_ListStuckAnalysisAsync_ReturnsOnlyOldInProgressVersionsTracked()
    {
        DateTimeOffset now = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
        (TechnicalNote note, NoteVersion stuck) = await SeedNoteAsync("2026.007", "NFE", "1.00");
        stuck.StartAnalysis(now.AddHours(-2));
        NoteVersion running = NoteVersion.Create(note.Id, "1.10", PublishedOn, PdfUrl, null);
        running.StartAnalysis(now.AddMinutes(-5));
        _context.Add(running);
        await _context.SaveChangesAsync();

        await using (NtRadarDbContext recovering = NewContext())
        {
            IReadOnlyList<NoteVersion> found = await new NoteVersionRepository(recovering).ListStuckAnalysisAsync(now.AddMinutes(-30));

            NoteVersion single = Assert.Single(found);
            Assert.Equal(stuck.Id, single.Id);
            Assert.Equal(now.AddHours(-2), single.AnalysisStartedAt);

            // Rastreada: a mudança de estado é gravada pela unidade de trabalho
            single.ResetAnalysis();
            await new UnitOfWork(recovering).SaveChangesAsync();
        }

        await using NtRadarDbContext reading = NewContext();
        Assert.Equal(AnalysisStatus.Pending, (await reading.NoteVersions.SingleAsync(v => v.Id == stuck.Id)).AnalysisStatus);
    }

    [Fact]
    public async Task AnalysisRepository_Add_IsPersistedBySaveChanges()
    {
        (_, NoteVersion version) = await SeedNoteAsync();
        Analysis analysis = Analysis.Create(version.Id, "modelo", "{\"headline\":\"Título\"}", ImpactLevel.Medium, DateTimeOffset.UtcNow);

        new AnalysisRepository(_context).Add(analysis);
        await new UnitOfWork(_context).SaveChangesAsync();

        await using NtRadarDbContext reading = NewContext();
        Analysis saved = await reading.Analyses.SingleAsync();
        Assert.Equal(analysis.Id, saved.Id);
        Assert.Equal("{\"headline\":\"Título\"}", saved.Content);
    }

    // T-304: análise vigente da versão (a mais recente), rastreada para a revisão humana alterar o conteúdo
    [Fact]
    public async Task AnalysisRepository_GetLatestByVersionAsync_ReturnsTheMostRecentAnalysisTracked()
    {
        (TechnicalNote note, NoteVersion version) = await SeedNoteAsync();
        NoteVersion other = NoteVersion.Create(note.Id, "1.10", PublishedOn, PdfUrl, null);
        DateTimeOffset now = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
        Analysis older = Analysis.Create(version.Id, "modelo", "{\"headline\":\"Antiga\"}", ImpactLevel.Low, now.AddHours(-2));
        Analysis latest = Analysis.Create(version.Id, "modelo", "{\"headline\":\"Vigente\"}", ImpactLevel.Low, now);
        Analysis ofOtherVersion = Analysis.Create(other.Id, "modelo", "{\"headline\":\"Outra\"}", ImpactLevel.Low, now.AddHours(1));
        _context.AddRange(other, older, latest, ofOtherVersion);
        await _context.SaveChangesAsync();

        await using (NtRadarDbContext editing = NewContext())
        {
            AnalysisRepository repository = new(editing);
            Analysis? found = await repository.GetLatestByVersionAsync(version.Id);

            Assert.Equal(latest.Id, found?.Id);
            Assert.Null(await repository.GetLatestByVersionAsync(Guid.NewGuid()));

            found!.ReviseContent("{\"headline\":\"Revisada\"}");
            await new UnitOfWork(editing).SaveChangesAsync();
        }

        await using NtRadarDbContext reading = NewContext();
        Assert.Equal("{\"headline\":\"Revisada\"}", (await reading.Analyses.SingleAsync(a => a.Id == latest.Id)).Content);
    }

    // F-002: análise já concluída de outra versão com o mesmo PDF (NT conjunta em outra categoria)
    [Fact]
    public async Task AnalysisRepository_FindLatestForSamePdfAsync_OnlyCompletedVersionsOfTheSamePdf()
    {
        string hash = new('a', 64);
        Category nfe = await _context.Categories.SingleAsync(c => c.Code == "NFE");
        Category cte = await _context.Categories.SingleAsync(c => c.Code == "CTE");
        TechnicalNote nfeNote = TechnicalNote.Create("NTC 2025.001", "Conjunta", nfe.Id);
        TechnicalNote cteNote = TechnicalNote.Create("NTC 2025.001", "Conjunta", cte.Id);
        NoteVersion analyzed = NoteVersion.Create(nfeNote.Id, null, PublishedOn, PdfUrl, hash);
        analyzed.StartAnalysis(DateTimeOffset.UnixEpoch);
        analyzed.CompleteAnalysis(false);
        NoteVersion pending = NoteVersion.Create(cteNote.Id, null, PublishedOn, new Uri("https://example.com/cte.pdf"), hash);
        NoteVersion otherPdf = NoteVersion.Create(cteNote.Id, "1.00", PublishedOn, new Uri("https://example.com/outro.pdf"), new string('b', 64));
        Analysis source = Analysis.Create(analyzed.Id, "modelo", "{}", ImpactLevel.Low, new DateTimeOffset(2026, 10, 22, 12, 0, 0, TimeSpan.Zero));
        _context.AddRange(nfeNote, cteNote, analyzed, pending, otherPdf, source);
        await _context.SaveChangesAsync();

        AnalysisRepository repository = new(NewContext());

        Assert.Equal(source.Id, (await repository.FindLatestForSamePdfAsync(hash, pending.Id))?.Id);
        Assert.Null(await repository.FindLatestForSamePdfAsync(hash, analyzed.Id));
        Assert.Null(await repository.FindLatestForSamePdfAsync(new string('b', 64), otherPdf.Id));
    }

    // ---------- Limpeza de NTs não vigentes (T-206) ----------

    [Fact]
    public async Task NoteCleanupRepository_ListNotesAsync_ReturnsOnlyTheCategorysNotes()
    {
        await SeedNoteAsync("2026.001", "NFE");
        await SeedNoteAsync("2026.002", "CTE");

        IReadOnlyList<StoredNote> notes = await new NoteCleanupRepository(_context).ListNotesAsync("NFE");

        Assert.Equal("2026.001", Assert.Single(notes).Number);
    }

    [Fact]
    public async Task NoteCleanupRepository_ListNotesAsync_CountsTrackingsAndAnnotations()
    {
        (TechnicalNote withData, _) = await SeedNoteAsync("2020.001");
        (TechnicalNote empty, _) = await SeedNoteAsync("2020.002");
        Tracking first = Tracking.Create(Guid.NewGuid(), withData.Id);
        Tracking second = Tracking.Create(Guid.NewGuid(), withData.Id);
        _context.AddRange(
            first,
            second,
            Annotation.Create(first.Id, "a", DateTimeOffset.UtcNow),
            Annotation.Create(first.Id, "b", DateTimeOffset.UtcNow),
            Annotation.Create(first.Id, "c", DateTimeOffset.UtcNow));
        await _context.SaveChangesAsync();

        IReadOnlyList<StoredNote> notes = await new NoteCleanupRepository(_context).ListNotesAsync("NFE");

        StoredNote data = notes.Single(n => n.Id == withData.Id);
        StoredNote none = notes.Single(n => n.Id == empty.Id);
        Assert.Equal((2, 3), (data.TrackingCount, data.AnnotationCount));
        Assert.Equal((0, 0), (none.TrackingCount, none.AnnotationCount));
    }

    [Fact]
    public async Task NoteCleanupRepository_DeletesTheNoteWithAllItsDependentsAndKeepsTheOthers()
    {
        (TechnicalNote doomed, NoteVersion doomedVersion) = await SeedNoteAsync("2020.001");
        (TechnicalNote kept, NoteVersion keptVersion) = await SeedNoteAsync("2026.001");
        Tracking doomedTracking = Tracking.Create(Guid.NewGuid(), doomed.Id);
        Tracking keptTracking = Tracking.Create(Guid.NewGuid(), kept.Id);
        _context.AddRange(
            doomedTracking,
            keptTracking,
            Annotation.Create(doomedTracking.Id, "nota", DateTimeOffset.UtcNow),
            Annotation.Create(keptTracking.Id, "nota", DateTimeOffset.UtcNow),
            Analysis.Create(doomedVersion.Id, "modelo", "{}", ImpactLevel.Low, DateTimeOffset.UtcNow),
            Analysis.Create(keptVersion.Id, "modelo", "{}", ImpactLevel.Low, DateTimeOffset.UtcNow),
            Milestone.Create(doomedVersion.Id, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "Marco", null),
            Milestone.Create(keptVersion.Id, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "Marco", null));
        await _context.SaveChangesAsync();

        await using (NtRadarDbContext cleaning = NewContext())
        {
            NoteCleanupRepository repository = new(cleaning);
            NoteDeletion deletion = (await repository.LoadForDeletionAsync(doomed.Id))!;
            Assert.Equal((1, 1, 1, 1, 1), (deletion.Versions.Count, deletion.Analyses.Count, deletion.Milestones.Count, deletion.Trackings.Count, deletion.Annotations.Count));

            deletion.Annotations.ToList().ForEach(repository.Remove);
            deletion.Trackings.ToList().ForEach(repository.Remove);
            deletion.Milestones.ToList().ForEach(repository.Remove);
            deletion.Analyses.ToList().ForEach(repository.Remove);
            deletion.Versions.ToList().ForEach(repository.Remove);
            repository.Remove(deletion.Note);
            await new UnitOfWork(cleaning).SaveChangesAsync();
        }

        await using NtRadarDbContext reading = NewContext();
        Assert.Equal(kept.Id, (await reading.TechnicalNotes.SingleAsync()).Id);
        Assert.Equal(keptVersion.Id, (await reading.NoteVersions.SingleAsync()).Id);
        Assert.Equal(keptVersion.Id, (await reading.Analyses.SingleAsync()).NoteVersionId);
        Assert.Equal(keptVersion.Id, (await reading.Milestones.SingleAsync()).NoteVersionId);
        Assert.Equal(keptTracking.Id, (await reading.Trackings.SingleAsync()).Id);
        Assert.Equal(keptTracking.Id, (await reading.Annotations.SingleAsync()).TrackingId);
    }

    [Fact]
    public async Task NoteCleanupRepository_LoadForDeletionAsync_ReturnsNullForUnknownNote()
    {
        Assert.Null(await new NoteCleanupRepository(_context).LoadForDeletionAsync(Guid.NewGuid()));
    }

    // ---------- Acompanhamento (T-501) ----------

    [Fact]
    public async Task TrackingRepository_Add_IsPersistedBySaveChanges()
    {
        (TechnicalNote note, _) = await SeedNoteAsync();
        Guid userId = Guid.NewGuid();
        Tracking tracking = Tracking.Create(userId, note.Id);
        tracking.ChangeStatus(TrackingStatus.InProgress);

        new TrackingRepository(_context).Add(tracking);
        await new UnitOfWork(_context).SaveChangesAsync();

        await using NtRadarDbContext reading = NewContext();
        Tracking saved = await reading.Trackings.SingleAsync();
        Assert.Equal((userId, note.Id, TrackingStatus.InProgress), (saved.UserId, saved.TechnicalNoteId, saved.Status));
    }

    [Fact]
    public async Task TrackingRepository_GetAsync_ReturnsTheUsersTrackedTrackingOrNull()
    {
        (TechnicalNote note, _) = await SeedNoteAsync();
        Guid userId = Guid.NewGuid();
        _context.AddRange(Tracking.Create(userId, note.Id), Tracking.Create(Guid.NewGuid(), note.Id));
        await _context.SaveChangesAsync();

        await using (NtRadarDbContext editing = NewContext())
        {
            TrackingRepository repository = new(editing);
            Tracking? found = await repository.GetAsync(userId, note.Id);

            Assert.Equal(userId, found?.UserId);
            Assert.Null(await repository.GetAsync(Guid.NewGuid(), note.Id));
            Assert.Null(await repository.GetAsync(userId, Guid.NewGuid()));

            found!.ChangeStatus(TrackingStatus.Implemented);
            await new UnitOfWork(editing).SaveChangesAsync();
        }

        await using NtRadarDbContext reading = NewContext();
        Assert.Equal(TrackingStatus.Implemented, (await reading.Trackings.SingleAsync(t => t.UserId == userId)).Status);
    }

    // Marcos gravados com o xmin "do banco" diferente de zero (o PostgreSQL nunca tem xmin 0 numa linha visível);
    // o InMemory guarda o valor informado na inclusão e confere o token no UPDATE/DELETE, como o WHERE xmin = @original
    private async Task<(NoteVersion Version, Milestone Replaced, Milestone Kept)> SeedMilestonesWithXminAsync(uint xmin = 5)
    {
        (_, NoteVersion version) = await SeedNoteAsync();
        Milestone replaced = Milestone.Create(version.Id, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "Homologação", "trecho");
        Milestone kept = Milestone.Create(version.Id, new DateOnly(2026, 12, 2), MilestoneType.Production, "Produção", null);
        _context.AddRange(replaced, kept);
        _context.Entry(replaced).Property("xmin").CurrentValue = xmin;
        _context.Entry(kept).Property("xmin").CurrentValue = xmin;
        await _context.SaveChangesAsync();

        await using NtRadarDbContext check = NewContext();
        Assert.Equal(xmin, check.Entry(await check.Milestones.SingleAsync(m => m.Id == replaced.Id)).Property<uint>("xmin").CurrentValue);
        return (version, replaced, kept);
    }

    // Revisão da T-305: a reanálise apaga os marcos da IA carregados pelo caminho de alteração (rastreado), que guarda o
    // xmin lido como valor original; o DELETE casa com a linha e não há conflito falso
    [Fact]
    public async Task MilestoneRepository_RemoveAfterListForUpdate_DeletesWithTheStoredXmin()
    {
        (NoteVersion version, Milestone replaced, Milestone kept) = await SeedMilestonesWithXminAsync();

        await using (NtRadarDbContext editing = NewContext())
        {
            MilestoneRepository repository = new(editing);
            Milestone loaded = (await repository.ListByVersionsForUpdateAsync([version.Id])).Single(m => m.Id == replaced.Id);
            Assert.Equal(5u, editing.Entry(loaded).Property<uint>("xmin").OriginalValue);

            repository.Remove(loaded);
            await new UnitOfWork(editing).SaveChangesAsync();
        }

        await using NtRadarDbContext reading = NewContext();
        Assert.Equal(kept.Id, (await reading.Milestones.SingleAsync()).Id);
    }

    // O perigo que a revisão apontou: um marco lido sem rastreamento não traz o xmin (propriedade de sombra), então o
    // Remove o anexaria com original 0 e o DELETE ... WHERE xmin = 0 não casaria com nada (conflito falso, sempre)
    [Fact]
    public async Task UntrackedMilestone_AttachedForDelete_SendsZeroAsOriginalXminAndConflicts()
    {
        (NoteVersion version, Milestone replaced, _) = await SeedMilestonesWithXminAsync();

        await using NtRadarDbContext editing = NewContext();
        Milestone untracked = (await new MilestoneRepository(editing).ListByVersionsAsync([version.Id])).Single(m => m.Id == replaced.Id);
        editing.Milestones.Remove(untracked);

        Assert.Equal(0u, editing.Entry(untracked).Property<uint>("xmin").OriginalValue);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => editing.SaveChangesAsync());
    }

    // Por isso o repositório recusa apagar um marco que o contexto não rastreia, em vez de gerar o conflito falso
    [Fact]
    public async Task MilestoneRepository_Remove_UntrackedMilestone_Throws()
    {
        (NoteVersion version, Milestone replaced, _) = await SeedMilestonesWithXminAsync();

        await using NtRadarDbContext editing = NewContext();
        MilestoneRepository repository = new(editing);
        Milestone untracked = (await repository.ListByVersionsAsync([version.Id])).Single(m => m.Id == replaced.Id);

        Assert.Throws<InvalidOperationException>(() => repository.Remove(untracked));
        Assert.Empty(editing.ChangeTracker.Entries());
    }

    // A leitura do Cronograma continua sem rastreamento
    [Fact]
    public async Task MilestoneRepository_ListByVersionsAsync_DoesNotTrack()
    {
        (NoteVersion version, _, _) = await SeedMilestonesWithXminAsync();

        await using NtRadarDbContext reading = NewContext();
        Assert.Equal(2, (await new MilestoneRepository(reading).ListByVersionsAsync([version.Id])).Count);
        Assert.Empty(reading.ChangeTracker.Entries());
    }

    // Alteração concorrente de verdade: outra operação gravou o marco (xmin mudou, 5 -> 6) depois da leitura rastreada
    [Fact]
    public async Task MilestoneRepository_RemoveAfterConcurrentChange_ThrowsConcurrentChangeConflict()
    {
        (NoteVersion version, Milestone replaced, _) = await SeedMilestonesWithXminAsync();

        await using NtRadarDbContext editing = NewContext();
        MilestoneRepository repository = new(editing);
        Milestone loaded = (await repository.ListByVersionsForUpdateAsync([version.Id])).Single(m => m.Id == replaced.Id);
        await using (NtRadarDbContext concurrent = NewContext())
        {
            Milestone other = await concurrent.Milestones.SingleAsync(m => m.Id == replaced.Id);
            other.Correct(new DateOnly(2026, 12, 20), MilestoneType.Homologation, "Corrigido em outra aba");
            concurrent.Entry(other).Property("xmin").CurrentValue = 6u;
            await concurrent.SaveChangesAsync();
        }

        repository.Remove(loaded);
        NtRadar.Application.Common.ConflictException conflict =
            await Assert.ThrowsAsync<NtRadar.Application.Common.ConflictException>(() => new UnitOfWork(editing).SaveChangesAsync());
        Assert.Equal(NtRadar.Application.Common.ConflictReason.ConcurrentChange, conflict.Reason);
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
