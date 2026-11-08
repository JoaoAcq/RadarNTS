using NtRadar.Application.Features.Categories;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.Timeline;

// Marco vigente no Cronograma e na faixa "Próximos marcos" do Radar: data, tipo, descrição, NT e versão de origem.
// DaysUntil: dias de hoje (Brasília) até a data (0 = hoje, negativo = já ocorreu); a tela agrupa por mês pela Date
public sealed record TimelineItemDto(
    Guid MilestoneId,
    DateOnly Date,
    MilestoneType Type,
    string Description,
    bool IsManuallyCorrected,
    int DaysUntil,
    Guid TechnicalNoteId,
    string NoteNumber,
    string NoteTitle,
    CategoryDto Category,
    Guid NoteVersionId,
    string? Version);
