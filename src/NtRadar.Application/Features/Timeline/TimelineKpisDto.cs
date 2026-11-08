namespace NtRadar.Application.Features.Timeline;

// Found: marcos vigentes encontrados; Next30Days: de hoje até hoje + 30 dias; Upcoming: de hoje em diante; Past: antes de hoje
public sealed record TimelineKpisDto(int Found, int Next30Days, int Upcoming, int Past);
