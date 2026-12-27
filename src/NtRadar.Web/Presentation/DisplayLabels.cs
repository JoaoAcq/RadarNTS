using NtRadar.Domain.Enums;

namespace NtRadar.Web.Presentation;

// Mapeamento enum -> rótulo, ícone e tom (plano de telas §2.1). Fica na Web: o Domain não sabe de tela.
public static class DisplayLabels
{
    // Categorias semeadas no banco (D-09); um código desconhecido aparece como o próprio código
    public static IReadOnlyList<CategoryLabel> Categories { get; } =
    [
        new("NFE", "NF-e/NFC-e"),
        new("CTE", "CT-e"),
        new("MDFE", "MDF-e"),
        new("NFSE", "NFS-e Nacional")
    ];

    public static DisplayLabel For(ImpactLevel impact) => impact switch
    {
        ImpactLevel.High => new("Impacto alto", "triangle-alert", Tone.Danger),
        ImpactLevel.Medium => new("Impacto médio", "circle-alert", Tone.Warning),
        ImpactLevel.Low => new("Impacto baixo", "info", Tone.Success),
        _ => throw Undefined(impact)
    };

    public static DisplayLabel For(AnalysisStatus status) => status switch
    {
        AnalysisStatus.Completed => new("Analisada", "circle-check", Tone.Success),
        AnalysisStatus.InProgress => new("Analisando", "loader-circle", Tone.Info),
        AnalysisStatus.Pending => new("Na fila", "clock", Tone.Neutral),
        AnalysisStatus.Failed => new("Falhou", "circle-alert", Tone.Danger),
        _ => throw Undefined(status)
    };

    public static DisplayLabel For(MilestoneType type) => type switch
    {
        MilestoneType.Homologation => new("Homologação", "flask-conical", Tone.Homologation),
        MilestoneType.Production => new("Produção", "rocket", Tone.Production),
        MilestoneType.Mandatory => new("Obrigatoriedade", "flag", Tone.Mandatory),
        _ => throw Undefined(type)
    };

    public static DisplayLabel For(TrackingStatus status) => status switch
    {
        TrackingStatus.NotStarted => new("Não iniciada", "circle", Tone.Neutral),
        TrackingStatus.InProgress => new("Em implementação", "clock", Tone.Info),
        TrackingStatus.Implemented => new("Implementada", "circle-check", Tone.Success),
        TrackingStatus.NotApplicable => new("Sem necessidade", "ban", Tone.Neutral),
        _ => throw Undefined(status)
    };

    // Rótulo da categoria pelo código (sem diferenciar maiúsculas)
    public static string Category(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        CategoryLabel? category = Categories.FirstOrDefault(
            item => string.Equals(item.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));
        return category?.Text ?? code;
    }

    // Ícone da categoria pelo código (sem diferenciar maiúsculas); desconhecida usa o ícone genérico de documento
    public static string CategoryIcon(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.Trim().ToUpperInvariant() switch
        {
            "NFE" => "receipt",
            "CTE" => "truck",
            "MDFE" => "package",
            "NFSE" => "building-2",
            _ => "file-text"
        };
    }

    private static ArgumentOutOfRangeException Undefined<TEnum>(TEnum value) where TEnum : struct, Enum =>
        new(nameof(value), value, $"Valor sem rótulo em {typeof(TEnum).Name}.");
}
