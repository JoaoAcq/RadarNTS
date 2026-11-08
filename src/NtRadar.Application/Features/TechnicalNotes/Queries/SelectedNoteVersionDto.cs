using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Versão exibida no Detalhe: PDF, estado da análise (tentativas, reanálise pedida, marcos a revisar) e os marcos dela
public sealed record SelectedNoteVersionDto(
    Guid Id,
    string? Version,
    DateOnly PublishedOn,
    Uri PdfUrl,
    string? PdfSha256,
    AnalysisStatus AnalysisStatus,
    int AnalysisAttempts,
    bool NeedsReanalysis,
    bool RequiresMilestoneReview,
    bool IsLatest,
    IReadOnlyList<MilestoneDetailDto> Milestones);
