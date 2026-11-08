using NtRadar.Application.Features.Timeline;
using NtRadar.Domain.Enums;

namespace NtRadar.Web.Presentation;

// Filtros do Cronograma, guardados na URL (?categoria=&tipo=&periodo=). Valores desconhecidos são ignorados.
// Category: código de uma categoria; AllCategories (categoria=todas) ignora as categorias do Perfil;
// sem nenhum dos dois vale o padrão (categorias do Perfil, quando logado)
public sealed record TimelineFilters(string? Category, bool AllCategories, MilestoneType? Type, TimelinePeriod Period)
{
    public const string Path = "/cronograma";

    public const string AllCategoriesValue = "todas";

    public static TimelineFilters Default { get; } = new(null, false, null, TimelinePeriod.Upcoming);

    public static TimelineFilters Parse(string? category, string? type, string? period)
    {
        string? trimmed = category?.Trim();
        bool all = string.Equals(trimmed, AllCategoriesValue, StringComparison.OrdinalIgnoreCase);
        string? code = all || string.IsNullOrEmpty(trimmed)
            ? null
            : DisplayLabels.Categories.FirstOrDefault(
                item => string.Equals(item.Code, trimmed, StringComparison.OrdinalIgnoreCase))?.Code;

        return new TimelineFilters(code, all, ParseType(type), ParsePeriod(period));
    }

    // Valor do select de categoria: "" = padrão
    public string CategoryValue => AllCategories ? AllCategoriesValue : Category ?? "";

    public string PeriodValue => PeriodToQuery(Period);

    public string TypeValue => Type is { } type ? TypeToQuery(type) : "";

    public string ToUrl()
    {
        var parts = new List<string>();
        if (CategoryValue.Length > 0)
        {
            parts.Add($"categoria={CategoryValue}");
        }

        if (Type is { } type)
        {
            parts.Add($"tipo={TypeToQuery(type)}");
        }

        if (Period != TimelinePeriod.Upcoming)
        {
            parts.Add($"periodo={PeriodToQuery(Period)}");
        }

        return parts.Count == 0 ? Path : $"{Path}?{string.Join('&', parts)}";
    }

    public static string TypeToQuery(MilestoneType type) => type switch
    {
        MilestoneType.Homologation => "homologacao",
        MilestoneType.Production => "producao",
        MilestoneType.Mandatory => "obrigatoriedade",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    public static string PeriodToQuery(TimelinePeriod period) => period switch
    {
        TimelinePeriod.Past => "ocorridos",
        TimelinePeriod.All => "todos",
        TimelinePeriod.Next30Days => "30dias",
        _ => "proximos"
    };

    private static MilestoneType? ParseType(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "homologacao" => MilestoneType.Homologation,
        "producao" => MilestoneType.Production,
        "obrigatoriedade" => MilestoneType.Mandatory,
        _ => null
    };

    private static TimelinePeriod ParsePeriod(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "ocorridos" => TimelinePeriod.Past,
        "todos" => TimelinePeriod.All,
        "30dias" => TimelinePeriod.Next30Days,
        _ => TimelinePeriod.Upcoming
    };
}
