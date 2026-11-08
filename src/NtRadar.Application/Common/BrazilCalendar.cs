namespace NtRadar.Application.Common;

// "Hoje" das telas no fuso de Brasília (America/Sao_Paulo), para contagens regressivas e para a janela dos próximos 30 dias.
// Os marcos são datas (DateOnly) do calendário brasileiro: usar a data UTC faria um marco de hoje virar "passado" entre
// 21h e 0h no horário de Brasília. O Brasil não tem horário de verão desde 2019, mas o fuso do sistema (IANA ou Windows)
// é usado quando existe; sem ele, cai para UTC-3 fixo.
public static class BrazilCalendar
{
    public const string TimeZoneId = "America/Sao_Paulo";

    // Janela padrão de "prazos próximos" (KPI do Radar e do Cronograma): de hoje até hoje + 30 dias, inclusive
    public const int UpcomingWindowDays = 30;

    private const string WindowsTimeZoneId = "E. South America Standard Time";

    public static TimeZoneInfo TimeZone { get; } = ResolveTimeZone();

    public static DateOnly Today(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), TimeZone).DateTime);
    }

    // Data entre hoje e hoje + UpcomingWindowDays (as duas pontas incluídas)
    public static bool IsWithinUpcomingWindow(DateOnly date, DateOnly today)
    {
        return date >= today && date <= today.AddDays(UpcomingWindowDays);
    }

    // Dias de hoje até a data (negativo quando já passou; 0 = hoje)
    public static int DaysUntil(DateOnly date, DateOnly today) => date.DayNumber - today.DayNumber;

    private static TimeZoneInfo ResolveTimeZone()
    {
        foreach (string id in new[] { TimeZoneId, WindowsTimeZoneId })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // Tenta o próximo identificador
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone(TimeZoneId, TimeSpan.FromHours(-3), TimeZoneId, TimeZoneId);
    }
}
