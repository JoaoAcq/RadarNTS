using NtRadar.Application.Common;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Features.TechnicalNotes;

// Testes do cadastro manual de NT, versões e marcos (T-104) com o fake em memória dos contratos
public class TechnicalNoteServiceTests
{
    private const string PdfUrl = "https://example.com/nt-2026-007.pdf";
    private static readonly DateOnly PublishedOn = new(2026, 10, 1);

    private readonly InMemoryStore _store = new();
    private readonly TechnicalNoteService _service;
    private readonly Category _nfe;

    public TechnicalNoteServiceTests()
    {
        _service = new TechnicalNoteService(_store, _store, _store, _store, _store);
        _nfe = _store.SeedCategory("NFE", "NF-e/NFC-e");
    }

    private static RegisterTechnicalNoteCommand RegisterCommand(string categoryCode = "NFE", string number = "2026.007", string? version = "1.00")
    {
        return new RegisterTechnicalNoteCommand(categoryCode, number, "Nota Técnica " + number, version, PublishedOn, PdfUrl);
    }

    private async Task<RegisteredTechnicalNote> RegisterNoteAsync(string? version = "1.00")
    {
        return await _service.RegisterAsync(RegisterCommand(version: version));
    }

    // ---------- Cadastro da NT com a primeira versão ----------

    [Fact]
    public async Task RegisterAsync_ValidCommand_SavesNoteAndFirstVersionTogether()
    {
        RegisteredTechnicalNote result = await _service.RegisterAsync(RegisterCommand(categoryCode: " nfe ", version: "1.10A"));

        TechnicalNote note = Assert.Single(_store.Notes);
        NoteVersion version = Assert.Single(_store.Versions);
        Assert.Equal(note.Id, result.TechnicalNoteId);
        Assert.Equal(version.Id, result.NoteVersionId);
        Assert.Equal(_nfe.Id, note.CategoryId);
        Assert.Equal("2026.007", note.Number);
        Assert.Equal(note.Id, version.TechnicalNoteId);
        Assert.Equal("1.10a", version.Version);
        Assert.Equal(PublishedOn, version.PublishedOn);
        Assert.Equal(new Uri(PdfUrl), version.PdfUrl);
        // Cadastro manual: sem hash do PDF e análise pendente
        Assert.Null(version.PdfSha256);
        Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
        // Uma gravação só: NT e versão juntas
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task RegisterAsync_WithoutVersion_IsAccepted()
    {
        await _service.RegisterAsync(RegisterCommand(version: "  "));

        Assert.Null(Assert.Single(_store.Versions).Version);
    }

    [Fact]
    public async Task RegisterAsync_UnknownCategory_ThrowsNotFound()
    {
        NotFoundException exception = await Assert.ThrowsAsync<NotFoundException>(
            () => _service.RegisterAsync(RegisterCommand(categoryCode: "XYZ")));

        Assert.Contains("XYZ", exception.Message);
        Assert.Equal(0, _store.SaveCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task RegisterAsync_BlankCategory_ThrowsDomainException(string categoryCode)
    {
        await Assert.ThrowsAsync<DomainException>(() => _service.RegisterAsync(RegisterCommand(categoryCode: categoryCode)));
    }

    [Theory]
    [InlineData("2026.007")]
    [InlineData(" 2026.007 ")]
    [InlineData("NTC 2026.001")]
    public async Task RegisterAsync_RepeatedNumberInSameCategory_IgnoringCase_Throws(string repeated)
    {
        await _service.RegisterAsync(RegisterCommand(number: repeated.Trim().ToLowerInvariant()));

        ConflictException exception = await Assert.ThrowsAsync<ConflictException>(
            () => _service.RegisterAsync(RegisterCommand(number: repeated.ToUpperInvariant())));

        Assert.Equal("Já existe uma NT com este número nesta categoria.", exception.Message);
        Assert.Single(_store.Notes);
        Assert.Single(_store.Versions);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task RegisterAsync_SameNumberInAnotherCategory_IsAccepted()
    {
        _store.SeedCategory("CTE", "CT-e");

        await _service.RegisterAsync(RegisterCommand(categoryCode: "NFE"));
        await _service.RegisterAsync(RegisterCommand(categoryCode: "CTE"));

        Assert.Equal(2, _store.Notes.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("não é url")]
    [InlineData("/relativa.pdf")]
    [InlineData("ftp://example.com/nt.pdf")]
    public async Task RegisterAsync_InvalidPdfUrl_ThrowsDomainException(string pdfUrl)
    {
        RegisterTechnicalNoteCommand command = RegisterCommand() with { PdfUrl = pdfUrl };

        DomainException exception = await Assert.ThrowsAsync<DomainException>(() => _service.RegisterAsync(command));

        Assert.Contains("URL do PDF", exception.Message);
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task RegisterAsync_BlankTitle_ThrowsDomainException()
    {
        RegisterTechnicalNoteCommand command = RegisterCommand() with { Title = " " };

        await Assert.ThrowsAsync<DomainException>(() => _service.RegisterAsync(command));
        Assert.Equal(0, _store.SaveCount);
    }

    // ---------- Nova versão ----------

    [Fact]
    public async Task AddVersionAsync_NewVersion_SavesIt()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync();

        NoteVersionDto result = await _service.AddVersionAsync(
            new AddNoteVersionCommand(registered.TechnicalNoteId, "1.10", new DateOnly(2026, 11, 1), "https://example.com/v110.pdf"));

        NoteVersion saved = Assert.Single(_store.Versions, version => version.Id == result.Id);
        Assert.Equal(registered.TechnicalNoteId, result.TechnicalNoteId);
        Assert.Equal("1.10", saved.Version);
        Assert.Equal(new DateOnly(2026, 11, 1), result.PublishedOn);
        Assert.Equal(new Uri("https://example.com/v110.pdf"), result.PdfUrl);
        Assert.Equal(2, _store.SaveCount);
    }

    // O Cronograma (MilestoneTimeline) lança exceção com versões repetidas: o cadastro não pode deixar entrar
    [Theory]
    [InlineData("1.00", "1.00")]
    [InlineData("1.10a", "1.10A")]
    [InlineData("1.00", " 1.00 ")]
    [InlineData("1.0", "1.00")]
    [InlineData("1.00", "v1.0")]
    [InlineData(null, null)]
    [InlineData(null, "  ")]
    public async Task AddVersionAsync_RepeatedVersion_ThrowsAndSavesNothing(string? existing, string? repeated)
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync(existing);

        ConflictException exception = await Assert.ThrowsAsync<ConflictException>(() => _service.AddVersionAsync(
            new AddNoteVersionCommand(registered.TechnicalNoteId, repeated, new DateOnly(2026, 11, 1), PdfUrl)));

        Assert.Equal("Esta versão já está cadastrada para a NT.", exception.Message);
        Assert.Single(_store.Versions);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task AddVersionAsync_UnknownNote_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.AddVersionAsync(
            new AddNoteVersionCommand(Guid.NewGuid(), "1.10", PublishedOn, PdfUrl)));
    }

    // ---------- Marcos ----------

    [Fact]
    public async Task AddMilestoneAsync_ValidCommand_SavesManualMilestone()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync();

        MilestoneDto result = await _service.AddMilestoneAsync(new AddMilestoneCommand(
            registered.NoteVersionId, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "  Início da homologação  "));

        Milestone saved = Assert.Single(_store.Milestones);
        Assert.Equal(saved.Id, result.Id);
        Assert.Equal(registered.NoteVersionId, result.NoteVersionId);
        Assert.Equal(new DateOnly(2026, 12, 1), result.Date);
        Assert.Equal(MilestoneType.Homologation, result.Type);
        Assert.Equal("Início da homologação", result.Description);
        // Cadastro manual: sem trecho do PDF e não é uma correção
        Assert.Null(result.SourceExcerpt);
        Assert.False(result.IsManuallyCorrected);
        Assert.Equal(2, _store.SaveCount);
    }

    [Fact]
    public async Task AddMilestoneAsync_UnknownVersion_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.AddMilestoneAsync(
            new AddMilestoneCommand(Guid.NewGuid(), new DateOnly(2026, 12, 1), MilestoneType.Production, "Produção")));
    }

    [Fact]
    public async Task AddMilestoneAsync_InvalidType_ThrowsDomainException()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync();

        await Assert.ThrowsAsync<DomainException>(() => _service.AddMilestoneAsync(
            new AddMilestoneCommand(registered.NoteVersionId, new DateOnly(2026, 12, 1), (MilestoneType)0, "Marco")));
        Assert.Empty(_store.Milestones);
    }

    [Fact]
    public async Task CorrectMilestoneAsync_ExistingMilestone_CorrectsAndSaves()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync();
        MilestoneDto added = await _service.AddMilestoneAsync(new AddMilestoneCommand(
            registered.NoteVersionId, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "Homologação"));

        MilestoneDto result = await _service.CorrectMilestoneAsync(new CorrectMilestoneCommand(
            added.Id, new DateOnly(2026, 12, 15), MilestoneType.Production, "Produção corrigida"));

        Milestone saved = Assert.Single(_store.Milestones);
        Assert.Equal(added.Id, result.Id);
        Assert.Equal(new DateOnly(2026, 12, 15), saved.Date);
        Assert.Equal(MilestoneType.Production, saved.Type);
        Assert.Equal("Produção corrigida", saved.Description);
        Assert.True(saved.IsManuallyCorrected);
        Assert.True(result.IsManuallyCorrected);
        Assert.Equal(3, _store.SaveCount);
    }

    [Fact]
    public async Task CorrectMilestoneAsync_UnknownMilestone_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.CorrectMilestoneAsync(
            new CorrectMilestoneCommand(Guid.NewGuid(), new DateOnly(2026, 12, 15), MilestoneType.Production, "Produção")));
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task CorrectMilestoneAsync_BlankDescription_ThrowsAndKeepsMilestone()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync();
        MilestoneDto added = await _service.AddMilestoneAsync(new AddMilestoneCommand(
            registered.NoteVersionId, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "Homologação"));

        await Assert.ThrowsAsync<DomainException>(() => _service.CorrectMilestoneAsync(
            new CorrectMilestoneCommand(added.Id, new DateOnly(2026, 12, 15), MilestoneType.Production, " ")));

        Milestone saved = Assert.Single(_store.Milestones);
        Assert.Equal("Homologação", saved.Description);
        Assert.False(saved.IsManuallyCorrected);
        Assert.Equal(2, _store.SaveCount);
    }

    // T-304: corrigir marco de uma versão em revisão de marcos funciona e a versão passa a decidir com ele
    [Fact]
    public async Task CorrectMilestoneAsync_VersionUnderMilestoneReview_CorrectsAndTheVersionDecides()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync("1.00");
        NoteVersion older = Assert.Single(_store.Versions);
        older.StartAnalysis(new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.Zero));
        older.CompleteAnalysis();
        _store.Milestones.Add(Milestone.Create(older.Id, new DateOnly(2026, 11, 1), MilestoneType.Production, "Antigo", "trecho antigo"));
        NoteVersionDto newerDto = await _service.AddVersionAsync(new AddNoteVersionCommand(registered.TechnicalNoteId, "1.10", new DateOnly(2026, 10, 10), PdfUrl));
        NoteVersion newer = _store.Versions.Single(v => v.Id == newerDto.Id);
        newer.StartAnalysis(new DateTimeOffset(2026, 10, 11, 0, 0, 0, TimeSpan.Zero));
        newer.CompleteAnalysis(requiresMilestoneReview: true);
        Milestone aiMilestone = Milestone.Create(newer.Id, new DateOnly(2027, 1, 1), MilestoneType.Production, "Produção", "trecho da análise anterior", 3);
        _store.Milestones.Add(aiMilestone);

        MilestoneDto result = await _service.CorrectMilestoneAsync(new CorrectMilestoneCommand(
            aiMilestone.Id, new DateOnly(2027, 2, 1), MilestoneType.Production, "Produção corrigida"));

        Assert.True(result.IsManuallyCorrected);
        Assert.Equal("trecho da análise anterior", aiMilestone.SourceExcerpt);
        Assert.True(newer.RequiresMilestoneReview);
        MilestoneDto effective = Assert.Single(await _service.GetEffectiveMilestonesAsync(registered.TechnicalNoteId));
        Assert.Equal(aiMilestone.Id, effective.Id);
        Assert.Equal(new DateOnly(2027, 2, 1), effective.Date);
    }

    // ---------- Marcos vigentes (MilestoneTimeline) ----------

    [Fact]
    public async Task GetEffectiveMilestonesAsync_SingleVersion_ReturnsItsMilestonesOrderedByDate()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync();
        await _service.AddMilestoneAsync(new AddMilestoneCommand(registered.NoteVersionId, new DateOnly(2027, 2, 1), MilestoneType.Production, "Produção"));
        await _service.AddMilestoneAsync(new AddMilestoneCommand(registered.NoteVersionId, new DateOnly(2026, 12, 1), MilestoneType.Homologation, "Homologação"));

        IReadOnlyList<MilestoneDto> result = await _service.GetEffectiveMilestonesAsync(registered.TechnicalNoteId);

        Assert.Equal([new DateOnly(2026, 12, 1), new DateOnly(2027, 2, 1)], result.Select(milestone => milestone.Date));
    }

    [Fact]
    public async Task GetEffectiveMilestonesAsync_NewerVersionWithMilestones_ReplacesOlderOnes()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync("1.00");
        await _service.AddMilestoneAsync(new AddMilestoneCommand(registered.NoteVersionId, new DateOnly(2026, 12, 1), MilestoneType.Production, "Produção v1.00"));

        NoteVersionDto newer = await _service.AddVersionAsync(
            new AddNoteVersionCommand(registered.TechnicalNoteId, "1.10", new DateOnly(2026, 11, 1), "https://example.com/v110.pdf"));
        await _service.AddMilestoneAsync(new AddMilestoneCommand(newer.Id, new DateOnly(2027, 3, 1), MilestoneType.Production, "Produção v1.10"));

        IReadOnlyList<MilestoneDto> result = await _service.GetEffectiveMilestonesAsync(registered.TechnicalNoteId);

        MilestoneDto effective = Assert.Single(result);
        Assert.Equal(newer.Id, effective.NoteVersionId);
        Assert.Equal("Produção v1.10", effective.Description);
        // O histórico continua gravado
        Assert.Equal(2, _store.Milestones.Count);
    }

    [Fact]
    public async Task GetEffectiveMilestonesAsync_NewerVersionWithoutMilestonesAndPendingAnalysis_KeepsOlderOnes()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync("1.00");
        await _service.AddMilestoneAsync(new AddMilestoneCommand(registered.NoteVersionId, new DateOnly(2026, 12, 1), MilestoneType.Production, "Produção v1.00"));
        await _service.AddVersionAsync(
            new AddNoteVersionCommand(registered.TechnicalNoteId, "1.10", new DateOnly(2026, 11, 1), "https://example.com/v110.pdf"));

        IReadOnlyList<MilestoneDto> result = await _service.GetEffectiveMilestonesAsync(registered.TechnicalNoteId);

        Assert.Equal(registered.NoteVersionId, Assert.Single(result).NoteVersionId);
    }

    [Fact]
    public async Task GetEffectiveMilestonesAsync_NoteWithoutMilestones_ReturnsEmpty()
    {
        RegisteredTechnicalNote registered = await RegisterNoteAsync();

        Assert.Empty(await _service.GetEffectiveMilestonesAsync(registered.TechnicalNoteId));
    }

    [Fact]
    public async Task GetEffectiveMilestonesAsync_UnknownNote_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _service.GetEffectiveMilestonesAsync(Guid.NewGuid()));
    }
}
