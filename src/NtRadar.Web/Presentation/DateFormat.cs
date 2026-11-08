using System.Globalization;

namespace NtRadar.Web.Presentation;

// Datas em pt-BR fixo ("03 de nov. de 2026", "01/10/2026"), sem depender da cultura nem do ICU do servidor
public static class DateFormat
{
    // Abreviações no padrão do ICU para pt-BR, fixas para o resultado ser igual em qualquer ambiente
    private static readonly string[] MonthAbbreviations =
        ["jan.", "fev.", "mar.", "abr.", "mai.", "jun.", "jul.", "ago.", "set.", "out.", "nov.", "dez."];

    public static string Long(DateOnly date) =>
        $"{date.Day:00} de {MonthAbbreviations[date.Month - 1]} de {date.Year:0000}";

    public static string Short(DateOnly date) =>
        date.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture);

    // Valor do atributo datetime de <time>
    public static string Iso(DateOnly date) =>
        date.ToString("yyyy'-'MM'-'dd", CultureInfo.InvariantCulture);

    // Instantes (ex.: data da análise) viram a data de Brasília
    public static string Long(DateTimeOffset moment) => Long(BrazilTime.ToDate(moment));

    public static string Short(DateTimeOffset moment) => Short(BrazilTime.ToDate(moment));

    // Data e hora de Brasília ("22/10/2026 às 13:05"), para instantes como o da última coleta
    public static string ShortWithTime(DateTimeOffset moment)
    {
        DateTimeOffset local = TimeZoneInfo.ConvertTime(moment, BrazilTime.Zone);
        return $"{Short(DateOnly.FromDateTime(local.DateTime))} às {local.ToString("HH':'mm", CultureInfo.InvariantCulture)}";
    }

    // Valor do atributo datetime de <time> para um instante
    public static string Iso(DateTimeOffset moment) => moment.ToString("O", CultureInfo.InvariantCulture);
}
