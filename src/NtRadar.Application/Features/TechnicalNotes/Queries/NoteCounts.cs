namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Contagens do Radar lidas do banco: NTs monitoradas, versões com análise concluída, categorias com pelo menos uma NT
// e categorias cadastradas
public sealed record NoteCounts(int MonitoredNotes, int CompletedAnalyses, int CategoriesCovered, int TotalCategories);
