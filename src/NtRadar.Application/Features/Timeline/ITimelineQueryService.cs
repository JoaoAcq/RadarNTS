namespace NtRadar.Application.Features.Timeline;

// Consulta do Cronograma (T-405); interface para os testes de componente (bUnit)
public interface ITimelineQueryService
{
    Task<TimelineDto> GetTimelineAsync(TimelineQuery query, CancellationToken cancellationToken = default);
}
