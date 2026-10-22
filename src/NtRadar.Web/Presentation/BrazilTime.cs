namespace NtRadar.Web.Presentation;

// Datas de prazo são de Brasília: o "hoje" não pode depender do fuso do servidor (Docker costuma rodar em UTC)
public static class BrazilTime
{
    // Desde 2019 não há horário de verão: se o sistema não tiver a base de fusos, UTC-3 fixo é equivalente
    public static TimeZoneInfo Zone { get; } = ResolveZone();

    public static DateOnly ToDate(DateTimeOffset moment) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, Zone).DateTime);

    public static DateOnly Today(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        return ToDate(timeProvider.GetUtcNow());
    }

    private static TimeZoneInfo ResolveZone()
    {
        foreach (string id in new[] { "America/Sao_Paulo", "E. South America Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // tenta o próximo identificador
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "Brasília", "Brasília");
    }
}
