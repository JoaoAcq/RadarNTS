namespace NtRadar.Application.Features.Timeline;

// Cronograma: KPIs (sobre categorias e tipo filtrados, sem o filtro de período, para servirem de atalho a ele), os marcos
// do período, as categorias aplicadas (vazio = todas) e se vieram do Perfil do usuário
public sealed record TimelineDto(
    TimelineKpisDto Kpis,
    IReadOnlyList<TimelineItemDto> Items,
    IReadOnlyList<string> CategoryCodes,
    bool UsesPreferredCategories,
    DateOnly Today);
