using System.Text.Json;
using System.Text.Json.Serialization;

namespace NtRadar.Application.Features.Analysis;

// Formato do conteúdo da análise gravado em JSONB (Analysis.Content, T-303) e lido de volta pelas telas (T-404).
// Grava o NoteAnalysisContent já validado (não a resposta bruta da IA): chaves em camelCase, enums como texto em
// camelCase ("high", "homologation"), datas ISO ("2026-09-01"). Serialize e Deserialize usam as mesmas opções.
// Sanitize remove o caractere nulo (\u0000) de todos os textos: o PostgreSQL recusa \u0000 em jsonb e em text
public static class NoteAnalysisContentJson
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static string Serialize(NoteAnalysisContent content)
    {
        ArgumentNullException.ThrowIfNull(content);

        return JsonSerializer.Serialize(content, SerializerOptions);
    }

    // Lança JsonException quando o texto não é um conteúdo de análise válido
    public static NoteAnalysisContent Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        return JsonSerializer.Deserialize<NoteAnalysisContent>(json, SerializerOptions)
            ?? throw new JsonException("O conteúdo da análise está vazio (null).");
    }

    // Remove \u0000 de todos os textos; itens que ficam sem o texto obrigatório (marco sem descrição ou trecho,
    // mudança sem descrição, documento sem título, ponto vazio) são descartados, como o parser faria
    public static NoteAnalysisContent Sanitize(NoteAnalysisContent content)
    {
        ArgumentNullException.ThrowIfNull(content);

        return new NoteAnalysisContent(
            Clean(content.Headline),
            Clean(content.Summary),
            Clean(content.Objective),
            content.Impact,
            CleanOptional(content.ImpactRationale),
            [.. content.KeyPoints.Select(Clean).Where(HasText)],
            [
                .. content.Milestones
                    .Select(milestone => milestone with { Description = Clean(milestone.Description), SourceExcerpt = Clean(milestone.SourceExcerpt) })
                    .Where(milestone => HasText(milestone.Description) && HasText(milestone.SourceExcerpt)),
            ],
            new DeveloperAnalysis(
                Clean(content.DeveloperAnalysis.Overview),
                [
                    .. content.DeveloperAnalysis.Changes
                        .Select(change => change with { Element = CleanOptional(change.Element), Description = Clean(change.Description) })
                        .Where(change => HasText(change.Description)),
                ]),
            [
                .. content.Documentation
                    .Select(document => document with { Title = Clean(document.Title), Description = CleanOptional(document.Description) })
                    .Where(document => HasText(document.Title)),
            ])
        {
            UnverifiedMilestones =
            [
                .. content.UnverifiedMilestones.Select(milestone => milestone with
                {
                    Description = Clean(milestone.Description),
                    SourceExcerpt = Clean(milestone.SourceExcerpt),
                    Reason = Clean(milestone.Reason),
                }),
            ],
        };
    }

    private static string Clean(string text) => text.Contains('\0', StringComparison.Ordinal) ? text.Replace("\0", string.Empty, StringComparison.Ordinal) : text;

    private static string? CleanOptional(string? text) => text is null ? null : Clean(text);

    private static bool HasText(string text) => !string.IsNullOrWhiteSpace(text);
}
