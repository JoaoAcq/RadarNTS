using NtRadar.Application.Features.Categories;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Detalhe da NT (T-404). Versions: todas, da mais recente para a mais antiga (seletor; IsLatest = false é "substituída").
// SelectedVersion: a pedida ou, sem pedido, a mais recente, com os marcos dela (IsEffective diz se valem no Cronograma).
// Analysis: análise vigente da versão selecionada (null sem análise).
// EffectiveMilestones: marcos vigentes da NT (MilestoneTimeline; podem ser de outra versão, ex.: a mais recente com
// RequiresMilestoneReview ou ainda sem análise cai para a anterior). KeyDates: cartões de homologação/produção/
// obrigatoriedade a partir dos vigentes. Tracking: só com usuário informado. Today: "hoje" em Brasília usado nas contagens
public sealed record TechnicalNoteDetailDto(
    Guid TechnicalNoteId,
    string Number,
    string Title,
    CategoryDto Category,
    IReadOnlyList<NoteVersionSummaryDto> Versions,
    SelectedNoteVersionDto SelectedVersion,
    NoteAnalysisDto? Analysis,
    IReadOnlyList<MilestoneDetailDto> EffectiveMilestones,
    KeyDatesDto KeyDates,
    PersonalTrackingDto? Tracking,
    DateOnly Today)
{
    // F-002: a mesma NT publicada em outros portais (NT conjunta), para o "Também publicada em"
    public IReadOnlyList<RelatedNoteDto> AlsoPublishedIn { get; init; } = [];
}
