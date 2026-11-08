namespace NtRadar.Application.Features.Timeline;

// Período do Cronograma, com "hoje" no fuso de Brasília. Upcoming: de hoje em diante (data crescente);
// Next30Days: de hoje até hoje + 30 dias, inclusive (data crescente); Past: antes de hoje (mais recente primeiro);
// All: todos (data crescente)
public enum TimelinePeriod
{
    Upcoming = 1,
    Past = 2,
    All = 3,
    Next30Days = 4
}
