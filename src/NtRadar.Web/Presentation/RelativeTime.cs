namespace NtRadar.Web.Presentation;

// Datas relativas em pt-BR para as anotações: "há instantes", "há 5 minutos", "há 1 hora", "há 3 dias".
// A partir de 30 dias mostra a data de Brasília (dd/MM/aaaa). Horário no futuro (relógio adiantado) = "há instantes"
public static class RelativeTime
{
    public static string Ago(DateTimeOffset moment, DateTimeOffset now)
    {
        TimeSpan age = now - moment;

        if (age < TimeSpan.FromMinutes(1))
        {
            return "há instantes";
        }

        if (age < TimeSpan.FromHours(1))
        {
            return Plural((int)age.TotalMinutes, "minuto", "minutos");
        }

        if (age < TimeSpan.FromDays(1))
        {
            return Plural((int)age.TotalHours, "hora", "horas");
        }

        if (age < TimeSpan.FromDays(30))
        {
            return Plural((int)age.TotalDays, "dia", "dias");
        }

        return DateFormat.Short(moment);
    }

    private static string Plural(int count, string singular, string plural) =>
        $"há {count} {(count == 1 ? singular : plural)}";
}
