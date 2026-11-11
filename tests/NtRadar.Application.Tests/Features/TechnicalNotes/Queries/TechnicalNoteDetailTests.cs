using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using AnalysisEntity = NtRadar.Domain.Entities.Analysis;

namespace NtRadar.Application.Tests.Features.TechnicalNotes.Queries;

// Detalhe da NT (T-407/T-404): versões e seleção, análise da versão selecionada, marcos vigentes da NT
// (MilestoneTimeline), cartões de data, sinalização de revisão de marcos e acompanhamento do usuário
public sealed class TechnicalNoteDetailTests
{
    private static readonly DateOnly Today = new(2026, 10, 22);
    private static readonly DateTimeOffset GeneratedAt = new(2026, 10, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 23, 2, 30, 0, TimeSpan.Zero));
    private readonly FakeNoteReadRepository _repository = new();

    private TechnicalNoteQueryService CreateService() => new(_repository, _time);

    private NoteFixture SeedTwoVersions(out NoteVersion v1, out NoteVersion v2)
    {
        NoteFixture note = NoteFixture.Create("2026.004", NoteFixture.Cte, "Evento novo");
        v1 = note.AddVersion("1.00", new DateOnly(2026, 9, 1));
        v2 = note.AddVersion("1.10", new DateOnly(2026, 10, 1));
        _repository.Details[note.Note.Id] = note.ToDetail();
        return note;
    }

    // F-002: a NT conjunta mostra em quais outros portais também foi publicada
    [Fact]
    public async Task Detail_CarriesTheSamePdfNotesOfOtherCategories()
    {
        NoteFixture note = SeedTwoVersions(out _, out _);
        RelatedNoteDto related = new(Guid.NewGuid(), "NTC 2025.001", NoteFixture.Nfe);
        _repository.Details[note.Note.Id] = _repository.Details[note.Note.Id] with { RelatedNotes = [related] };

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id);

        Assert.Equal([related], detail!.AlsoPublishedIn);
    }

    [Fact]
    public async Task Detail_UnknownNote_ReturnsNull()
    {
        Assert.Null(await CreateService().GetTechnicalNoteDetailAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Detail_VersionOfAnotherNote_ReturnsNull()
    {
        SeedTwoVersions(out _, out _);
        NoteFixture other = NoteFixture.Create("2026.005");
        NoteVersion foreign = other.AddVersion("1.00", new DateOnly(2026, 10, 1));
        Guid noteId = _repository.Details.Keys.Single();

        Assert.Null(await CreateService().GetTechnicalNoteDetailAsync(noteId, foreign.Id));
    }

    [Fact]
    public async Task Detail_DefaultsToLatestVersion_AndListsVersionsNewestFirst()
    {
        NoteFixture note = SeedTwoVersions(out NoteVersion v1, out NoteVersion v2);

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id);

        Assert.NotNull(detail);
        Assert.Equal("2026.004", detail.Number);
        Assert.Equal("Evento novo", detail.Title);
        Assert.Equal(NoteFixture.Cte, detail.Category);
        Assert.Equal(Today, detail.Today);
        Assert.Equal([v2.Id, v1.Id], detail.Versions.Select(version => version.Id));
        Assert.Equal([true, false], detail.Versions.Select(version => version.IsLatest));
        Assert.Equal(v2.Id, detail.SelectedVersion.Id);
        Assert.True(detail.SelectedVersion.IsLatest);
        Assert.Equal(v2.PdfUrl, detail.SelectedVersion.PdfUrl);
        Assert.Null(detail.Analysis);
        Assert.Null(detail.Tracking);
    }

    [Fact]
    public async Task Detail_OldVersionSelected_ShowsItsMilestonesAsNotEffective_AndTheNoteEffectiveMilestones()
    {
        NoteFixture note = SeedTwoVersions(out NoteVersion v1, out NoteVersion v2);
        Milestone old = note.AddMilestone(v1, new DateOnly(2026, 11, 1), MilestoneType.Homologation, "Antigo");
        Milestone current = note.AddMilestone(v2, new DateOnly(2026, 11, 10), MilestoneType.Homologation, "Novo", sourcePage: 4);
        _repository.Details[note.Note.Id] = note.ToDetail();

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id, v1.Id);

        Assert.NotNull(detail);
        Assert.Equal(v1.Id, detail.SelectedVersion.Id);
        Assert.False(detail.SelectedVersion.IsLatest);
        MilestoneDetailDto selected = Assert.Single(detail.SelectedVersion.Milestones);
        Assert.Equal(old.Id, selected.Id);
        Assert.False(selected.IsEffective);

        MilestoneDetailDto effective = Assert.Single(detail.EffectiveMilestones);
        Assert.Equal(current.Id, effective.Id);
        Assert.True(effective.IsEffective);
        Assert.Equal(v2.Id, effective.NoteVersionId);
        Assert.Equal("1.10", effective.Version);
        Assert.Equal("trecho do PDF", effective.SourceExcerpt);
        Assert.Equal(4, effective.SourcePage);
        Assert.Equal(19, effective.DaysUntil);
    }

    // Versão mais recente concluída com marcos a revisar (sem marcos verificados): a NT continua com as datas da anterior
    [Fact]
    public async Task Detail_RequiresMilestoneReview_IsFlagged_AndEffectiveMilestonesFallBackToPreviousVersion()
    {
        NoteFixture note = NoteFixture.Create("2026.002");
        NoteVersion v1 = note.AddVersion("1.00", new DateOnly(2026, 9, 1));
        NoteVersion v2 = note.AddVersion("1.01", new DateOnly(2026, 10, 1), requiresMilestoneReview: true);
        Milestone previous = note.AddMilestone(v1, new DateOnly(2026, 12, 1), MilestoneType.Production, "Produção", manuallyCorrected: true);
        _repository.Details[note.Note.Id] = note.ToDetail();

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id);

        Assert.NotNull(detail);
        Assert.Equal(v2.Id, detail.SelectedVersion.Id);
        Assert.True(detail.SelectedVersion.RequiresMilestoneReview);
        Assert.Empty(detail.SelectedVersion.Milestones);
        MilestoneDetailDto effective = Assert.Single(detail.EffectiveMilestones);
        Assert.Equal(previous.Id, effective.Id);
        Assert.Equal(v1.Id, effective.NoteVersionId);
        Assert.True(effective.IsManuallyCorrected);
        Assert.Equal(previous.Id, detail.KeyDates.Production?.Id);
    }

    [Fact]
    public async Task Detail_ExposesAnalysisStateOfTheSelectedVersion()
    {
        NoteFixture note = NoteFixture.Create("2026.009");
        NoteVersion failed = note.AddVersion("1.00", new DateOnly(2026, 10, 1), AnalysisStatus.Failed);
        _repository.Details[note.Note.Id] = note.ToDetail();

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id);

        Assert.NotNull(detail);
        Assert.Equal(AnalysisStatus.Failed, detail.SelectedVersion.AnalysisStatus);
        Assert.Equal(1, detail.SelectedVersion.AnalysisAttempts);
        Assert.Equal(failed.Id, detail.SelectedVersion.Id);
        Assert.Equal(AnalysisStatus.Failed, Assert.Single(detail.Versions).AnalysisStatus);
    }

    [Fact]
    public async Task Detail_DeserializesTheAnalysisOfTheSelectedVersion_WithUnverifiedAndPromotedMilestones()
    {
        NoteFixture note = SeedTwoVersions(out _, out NoteVersion v2);
        Guid promotedId = Guid.NewGuid();
        NoteAnalysisContent content = new(
            "Manchete",
            "Resumo",
            "Objetivo",
            ImpactLevel.High,
            "Muitos campos",
            ["Ponto 1"],
            [new AnalyzedMilestone(new DateOnly(2026, 11, 10), MilestoneType.Homologation, "Homologação", "trecho")],
            new DeveloperAnalysis("Visão", [new DeveloperChange(DeveloperChangeKind.Field, "vTotTrib", "Novo campo")]),
            [new DocumentationReference("Manual", null, new Uri("https://example.com/manual.pdf"))])
        {
            UnverifiedMilestones =
            [
                new UnverifiedMilestone(new DateOnly(2027, 1, 1), MilestoneType.Mandatory, "Obrigatório", "trecho", "Trecho não encontrado") { PromotedMilestoneId = promotedId },
                new UnverifiedMilestone(new DateOnly(2027, 2, 1), MilestoneType.Production, "Produção", "trecho", "Trecho não encontrado"),
            ],
        };
        AnalysisEntity analysis = AnalysisEntity.Create(v2.Id, "modelo-teste", NoteAnalysisContentJson.Serialize(content), ImpactLevel.High, GeneratedAt);
        _repository.LatestAnalyses[v2.Id] = analysis;

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id);

        Assert.NotNull(detail?.Analysis);
        Assert.Equal(analysis.Id, detail.Analysis.AnalysisId);
        Assert.Equal("modelo-teste", detail.Analysis.AiModel);
        Assert.Equal(GeneratedAt, detail.Analysis.GeneratedAt);
        Assert.Equal(ImpactLevel.High, detail.Analysis.Impact);
        Assert.NotNull(detail.Analysis.Content);
        Assert.Equal("Manchete", detail.Analysis.Content.Headline);
        Assert.Equal("vTotTrib", Assert.Single(detail.Analysis.Content.DeveloperAnalysis.Changes).Element);
        Assert.Equal([promotedId, null], detail.Analysis.Content.UnverifiedMilestones.Select(item => item.PromotedMilestoneId));
    }

    [Fact]
    public async Task Detail_UnreadableAnalysisContent_KeepsTheAnalysisWithoutContent()
    {
        NoteFixture note = SeedTwoVersions(out _, out NoteVersion v2);
        _repository.LatestAnalyses[v2.Id] = AnalysisEntity.Create(v2.Id, "modelo-teste", "{\"headline\": 10}", ImpactLevel.Low, GeneratedAt);

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id);

        Assert.NotNull(detail?.Analysis);
        Assert.Null(detail.Analysis.Content);
        Assert.Equal(ImpactLevel.Low, detail.Analysis.Impact);
    }

    // Cartões de data: o próximo marco de cada tipo; se todos já passaram, o mais recente
    [Fact]
    public async Task Detail_KeyDates_UseNextUpcomingMilestoneElseTheLatestPast()
    {
        NoteFixture note = NoteFixture.Create("2026.001");
        NoteVersion version = note.AddVersion("1.00", new DateOnly(2026, 9, 1));
        note.AddMilestone(version, new DateOnly(2026, 9, 1), MilestoneType.Homologation, "Início homologação");
        Milestone nextHomologation = note.AddMilestone(version, new DateOnly(2026, 11, 1), MilestoneType.Homologation, "Fim homologação");
        note.AddMilestone(version, new DateOnly(2026, 10, 1), MilestoneType.Production, "Produção 1");
        Milestone lastProduction = note.AddMilestone(version, new DateOnly(2026, 10, 21), MilestoneType.Production, "Produção 2");
        _repository.Details[note.Note.Id] = note.ToDetail();

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id);

        Assert.NotNull(detail);
        Assert.Equal(nextHomologation.Id, detail.KeyDates.Homologation?.Id);
        Assert.Equal(10, detail.KeyDates.Homologation?.DaysUntil);
        Assert.Equal(lastProduction.Id, detail.KeyDates.Production?.Id);
        Assert.Equal(-1, detail.KeyDates.Production?.DaysUntil);
        Assert.Null(detail.KeyDates.Mandatory);
        Assert.Equal(4, detail.EffectiveMilestones.Count);
        Assert.Equal(detail.EffectiveMilestones.OrderBy(m => m.Date).Select(m => m.Id), detail.EffectiveMilestones.Select(m => m.Id));
    }

    [Fact]
    public async Task Detail_WithUserWithoutTracking_IsNotStartedAndNotTracked()
    {
        NoteFixture note = SeedTwoVersions(out _, out _);

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id, userId: Guid.NewGuid());

        Assert.NotNull(detail?.Tracking);
        Assert.Equal(TrackingStatus.NotStarted, detail.Tracking.Status);
        Assert.False(detail.Tracking.IsTracked);
        Assert.Empty(detail.Tracking.Annotations);
    }

    [Fact]
    public async Task Detail_WithUserTracking_ReturnsStatusAndAnnotationsNewestFirst()
    {
        NoteFixture note = SeedTwoVersions(out _, out _);
        Guid userId = Guid.NewGuid();
        Tracking tracking = Tracking.Create(userId, note.Note.Id);
        tracking.ChangeStatus(TrackingStatus.InProgress);
        Annotation older = Annotation.Create(tracking.Id, "Primeira", new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero));
        Annotation newer = Annotation.Create(tracking.Id, "Segunda", new DateTimeOffset(2026, 10, 5, 9, 0, 0, TimeSpan.Zero));
        _repository.Trackings[(userId, note.Note.Id)] = new TrackingData(tracking, [older, newer]);

        TechnicalNoteDetailDto? detail = await CreateService().GetTechnicalNoteDetailAsync(note.Note.Id, userId: userId);

        Assert.NotNull(detail?.Tracking);
        Assert.Equal(TrackingStatus.InProgress, detail.Tracking.Status);
        Assert.True(detail.Tracking.IsTracked);
        Assert.Equal(["Segunda", "Primeira"], detail.Tracking.Annotations.Select(annotation => annotation.Text));
        Assert.Equal(newer.Id, detail.Tracking.Annotations[0].Id);
    }
}
