using NtRadar.Application.Features.Timeline;

namespace NtRadar.Web.Tests.Support;

// ITimelineQueryService de mentira: devolve o cronograma informado, falha ou espera o teste liberar a resposta
public sealed class FakeTimelineQueryService(Func<TimelineQuery, Task<TimelineDto>> handler) : ITimelineQueryService
{
    public FakeTimelineQueryService(TimelineDto timeline) : this(_ => Task.FromResult(timeline))
    {
    }

    public int Calls { get; private set; }

    public TimelineQuery? LastQuery { get; private set; }

    public Task<TimelineDto> GetTimelineAsync(TimelineQuery query, CancellationToken cancellationToken = default)
    {
        Calls++;
        LastQuery = query;
        return handler(query);
    }

    public static FakeTimelineQueryService Failing() =>
        new(_ => throw new InvalidOperationException("falha simulada"));
}
