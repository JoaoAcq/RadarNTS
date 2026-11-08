namespace NtRadar.Application.Features.Radar;

// Consulta do Radar (T-402); interface para os testes de componente (bUnit)
public interface IRadarQueryService
{
    // recentCount: cards de publicações recentes; upcomingCount: marcos da faixa "Próximos marcos"
    Task<RadarSummaryDto> GetRadarSummaryAsync(int recentCount = 6, int upcomingCount = 5, CancellationToken cancellationToken = default);
}
