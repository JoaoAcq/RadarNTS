using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Enums;

namespace NtRadar.Web.Tests.Support;

// Dados fictícios e genéricos para os testes do Detalhe da NT
public static class NoteDetailTestData
{
    public static readonly Guid NoteId = Guid.Parse("00000000-0000-0000-0000-0000000000d1");

    public static readonly Guid LatestVersionId = Guid.Parse("00000000-0000-0000-0000-0000000000e2");

    public static readonly Guid OldVersionId = Guid.Parse("00000000-0000-0000-0000-0000000000e1");

    public static readonly Guid AnalysisId = Guid.Parse("00000000-0000-0000-0000-0000000000f1");

    public static MilestoneDetailDto Milestone(
        MilestoneType type = MilestoneType.Homologation,
        DateOnly? date = null,
        int daysUntil = 5,
        bool effective = true,
        bool corrected = false,
        string? excerpt = "Trecho original do PDF.",
        int? page = 3,
        string description = "Descrição do marco.",
        Guid? id = null,
        Guid? versionId = null) =>
        new(id ?? Guid.NewGuid(), versionId ?? LatestVersionId, "1.10", date ?? new DateOnly(2026, 10, 13), type,
            description, excerpt, page, corrected, effective, daysUntil);

    public static UnverifiedMilestone Unverified(
        string description = "Marco que a IA não comprovou no PDF.",
        MilestoneType type = MilestoneType.Production,
        DateOnly? date = null,
        Guid? promotedId = null) =>
        new(date ?? new DateOnly(2026, 12, 1), type, description, "Trecho citado pela IA.", "Trecho não encontrado no PDF.")
        {
            PromotedMilestoneId = promotedId
        };

    public static NoteAnalysisContent Content(
        IReadOnlyList<UnverifiedMilestone>? unverified = null,
        IReadOnlyList<DocumentationReference>? documentation = null,
        DeveloperAnalysis? developer = null) =>
        new(
            "Destaque da nota",
            "Resumo em poucas palavras da nota.",
            "Objetivo da nota técnica.",
            ImpactLevel.High,
            "Justificativa do impacto alto.",
            ["Primeiro ponto principal", "Segundo ponto principal"],
            [],
            developer ?? new DeveloperAnalysis(
                "Visão geral técnica.",
                [
                    new DeveloperChange(DeveloperChangeKind.Field, "vTotTrib", "Novo campo de tributos."),
                    new DeveloperChange(DeveloperChangeKind.ValidationRule, "Regra 123", "Nova rejeição."),
                    new DeveloperChange(DeveloperChangeKind.Field, null, "Campo sem nome citado."),
                ]),
            documentation ?? [new DocumentationReference("Manual de Integração", "Versão atual", new Uri("https://exemplo.gov.br/manual"))])
        {
            UnverifiedMilestones = unverified ?? []
        };

    public static TechnicalNoteDetailDto Detail(
        AnalysisStatus status = AnalysisStatus.Completed,
        bool requiresReview = false,
        bool isLatest = true,
        IReadOnlyList<MilestoneDetailDto>? milestones = null,
        KeyDatesDto? keyDates = null,
        NoteAnalysisContent? content = null,
        bool withAnalysis = true,
        bool withContent = true,
        Uri? pdfUrl = null,
        PersonalTrackingDto? tracking = null)
    {
        Guid selectedId = isLatest ? LatestVersionId : OldVersionId;
        List<MilestoneDetailDto> selectedMilestones =
            [.. milestones ?? [Milestone(), Milestone(MilestoneType.Production, new DateOnly(2026, 11, 16), 39)]];

        NoteAnalysisDto? analysis = withAnalysis
            ? new NoteAnalysisDto(AnalysisId, "gemini-2.5-flash", new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero),
                ImpactLevel.High, withContent ? content ?? Content() : null)
            : null;

        return new TechnicalNoteDetailDto(
            NoteId,
            "2026.004",
            "Ajustes no layout do documento",
            RadarTestData.CteCategory,
            [
                new NoteVersionSummaryDto(LatestVersionId, "1.10", new DateOnly(2026, 10, 1), status, true),
                new NoteVersionSummaryDto(OldVersionId, "1.00", new DateOnly(2026, 9, 1), AnalysisStatus.Completed, false),
            ],
            new SelectedNoteVersionDto(
                selectedId, isLatest ? "1.10" : "1.00", isLatest ? new DateOnly(2026, 10, 1) : new DateOnly(2026, 9, 1),
                pdfUrl ?? new Uri("https://portal.exemplo.gov.br/nt.pdf"), "ab12cd34", status, 1, false, requiresReview, isLatest,
                selectedMilestones),
            analysis,
            selectedMilestones.Where(m => m.IsEffective).ToList(),
            keyDates ?? new KeyDatesDto(
                selectedMilestones.FirstOrDefault(m => m.Type == MilestoneType.Homologation && m.IsEffective),
                selectedMilestones.FirstOrDefault(m => m.Type == MilestoneType.Production && m.IsEffective),
                null),
            tracking,
            new DateOnly(2026, 10, 8));
    }
}
