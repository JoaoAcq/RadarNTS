using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Enums;

namespace NtRadar.Web.Presentation;

// Estado da lista de Notas Técnicas, guardado na URL (?q=&categoria=&impacto=&analise=&acompanhamento=&ordem=&pagina=).
// Valores desconhecidos são ignorados. Ordem e página não contam como filtro ativo.
public sealed record NoteListFilters(
    string? Text,
    string? Category,
    ImpactLevel? Impact,
    AnalysisStatus? AnalysisStatus,
    TrackingStatus? Tracking,
    TechnicalNoteOrder Order,
    int Page)
{
    public const string Path = "/notas";

    // Teto da página na URL (evita overflow no cálculo do offset); acima disso a lista já volta vazia
    public const int MaxPage = TechnicalNoteSearchQuery.MaxPage;

    public static NoteListFilters Default { get; } = new(null, null, null, null, null, TechnicalNoteOrder.Recent, 1);

    public static NoteListFilters Parse(
        string? text, string? category, string? impact, string? analysis, string? tracking, string? order, string? page)
    {
        string? trimmedText = text?.Trim();
        if (string.IsNullOrEmpty(trimmedText))
        {
            trimmedText = null;
        }
        else if (trimmedText.Length > TechnicalNoteSearchQuery.MaxTextLength)
        {
            trimmedText = trimmedText[..TechnicalNoteSearchQuery.MaxTextLength].TrimEnd();
        }

        string? code = DisplayLabels.Categories.FirstOrDefault(
            item => string.Equals(item.Code, category?.Trim(), StringComparison.OrdinalIgnoreCase))?.Code;

        int pageNumber = int.TryParse(page, out int parsed) && parsed >= 1 ? Math.Min(parsed, MaxPage) : 1;

        return new NoteListFilters(
            trimmedText,
            code,
            ParseImpact(impact),
            ParseAnalysis(analysis),
            ParseTracking(tracking),
            order?.Trim().ToLowerInvariant() == "numero" ? TechnicalNoteOrder.Number : TechnicalNoteOrder.Recent,
            pageNumber);
    }

    public string CategoryValue => Category ?? "";

    public string ImpactValue => Impact is { } impact ? ImpactToQuery(impact) : "";

    public string AnalysisValue => AnalysisStatus is { } status ? AnalysisToQuery(status) : "";

    public string TrackingValue => Tracking is { } tracking ? TrackingToQuery(tracking) : "";

    public string OrderValue => Order == TechnicalNoteOrder.Number ? "numero" : "recentes";

    public int ActiveCount =>
        (Text is null ? 0 : 1) + (Category is null ? 0 : 1) + (Impact is null ? 0 : 1)
        + (AnalysisStatus is null ? 0 : 1) + (Tracking is null ? 0 : 1);

    public bool HasActiveFilters => ActiveCount > 0;

    public NoteListFilters WithPage(int page) => this with { Page = Math.Max(1, page) };

    // Remove todos os filtros (mantém a ordem) e volta para a página 1
    public NoteListFilters Cleared() => Default with { Order = Order };

    public string ToUrl()
    {
        var parts = new List<string>();
        if (Text is not null)
        {
            parts.Add($"q={Uri.EscapeDataString(Text)}");
        }

        AddIfSet(parts, "categoria", CategoryValue);
        AddIfSet(parts, "impacto", ImpactValue);
        AddIfSet(parts, "analise", AnalysisValue);
        AddIfSet(parts, "acompanhamento", TrackingValue);

        if (Order != TechnicalNoteOrder.Recent)
        {
            parts.Add($"ordem={OrderValue}");
        }

        if (Page > 1)
        {
            parts.Add($"pagina={Page}");
        }

        return parts.Count == 0 ? Path : $"{Path}?{string.Join('&', parts)}";
    }

    public static string ImpactToQuery(ImpactLevel impact) => impact switch
    {
        ImpactLevel.High => "alto",
        ImpactLevel.Medium => "medio",
        ImpactLevel.Low => "baixo",
        _ => throw new ArgumentOutOfRangeException(nameof(impact), impact, null)
    };

    public static string AnalysisToQuery(AnalysisStatus status) => status switch
    {
        Domain.Enums.AnalysisStatus.Pending => "pendente",
        Domain.Enums.AnalysisStatus.InProgress => "analisando",
        Domain.Enums.AnalysisStatus.Completed => "concluida",
        Domain.Enums.AnalysisStatus.Failed => "falhou",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    public static string TrackingToQuery(TrackingStatus status) => status switch
    {
        TrackingStatus.NotStarted => "nao-iniciada",
        TrackingStatus.InProgress => "em-andamento",
        TrackingStatus.Implemented => "implementada",
        TrackingStatus.NotApplicable => "sem-necessidade",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    private static void AddIfSet(List<string> parts, string name, string value)
    {
        if (value.Length > 0)
        {
            parts.Add($"{name}={value}");
        }
    }

    private static ImpactLevel? ParseImpact(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "alto" => ImpactLevel.High,
        "medio" => ImpactLevel.Medium,
        "baixo" => ImpactLevel.Low,
        _ => null
    };

    private static AnalysisStatus? ParseAnalysis(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "pendente" => Domain.Enums.AnalysisStatus.Pending,
        "analisando" => Domain.Enums.AnalysisStatus.InProgress,
        "concluida" => Domain.Enums.AnalysisStatus.Completed,
        "falhou" => Domain.Enums.AnalysisStatus.Failed,
        _ => null
    };

    private static TrackingStatus? ParseTracking(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "nao-iniciada" => TrackingStatus.NotStarted,
        "em-andamento" => TrackingStatus.InProgress,
        "implementada" => TrackingStatus.Implemented,
        "sem-necessidade" => TrackingStatus.NotApplicable,
        _ => null
    };
}
