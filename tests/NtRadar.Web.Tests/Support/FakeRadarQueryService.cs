using NtRadar.Application.Features.Radar;

namespace NtRadar.Web.Tests.Support;

// IRadarQueryService de mentira: devolve o resumo informado, falha ou espera o teste liberar a resposta
public sealed class FakeRadarQueryService(Func<Task<RadarSummaryDto>> handler) : IRadarQueryService
{
    public FakeRadarQueryService(RadarSummaryDto summary) : this(() => Task.FromResult(summary))
    {
    }

    public int Calls { get; private set; }

    public int? RecentCount { get; private set; }

    public int? UpcomingCount { get; private set; }

    public Task<RadarSummaryDto> GetRadarSummaryAsync(int recentCount = 6, int upcomingCount = 5, CancellationToken cancellationToken = default)
    {
        Calls++;
        RecentCount = recentCount;
        UpcomingCount = upcomingCount;
        return handler();
    }

    public static FakeRadarQueryService Failing() =>
        new(() => throw new InvalidOperationException("falha simulada"));
}
