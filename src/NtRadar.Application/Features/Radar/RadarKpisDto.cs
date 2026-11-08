namespace NtRadar.Application.Features.Radar;

// KPIs do Radar: NTs monitoradas, versões com análise concluída, marcos vigentes de hoje até hoje + 30 dias (Brasília,
// todas as categorias), categorias com pelo menos uma NT e categorias cadastradas
public sealed record RadarKpisDto(int MonitoredNotes, int CompletedAnalyses, int MilestonesNext30Days, int CategoriesCovered, int TotalCategories);
