using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Marco no Detalhe (MilestoneItem): trecho e página de origem no PDF, correção manual, versão de onde vem,
// se vale no Cronograma (IsEffective) e dias até a data (negativo = já passou)
public sealed record MilestoneDetailDto(
    Guid Id,
    Guid NoteVersionId,
    string? Version,
    DateOnly Date,
    MilestoneType Type,
    string Description,
    string? SourceExcerpt,
    int? SourcePage,
    bool IsManuallyCorrected,
    bool IsEffective,
    int DaysUntil);
