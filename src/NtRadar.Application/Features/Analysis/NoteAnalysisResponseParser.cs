using System.Globalization;
using System.Text;
using System.Text.Json;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.Analysis;

// Lê e valida o JSON devolvido pela IA (regras puras, sem provedor).
// - JSON malformado, que não é objeto, sem headline/summary/objective ou com impacto inválido: AnalysisFailedException
//   (InvalidOutput), porque sem isso não há resumo executivo para exibir.
// - Item inválido de lista (marco com data impossível, tipo desconhecido, descrição ou trecho de origem vazios; marco
//   duplicado; mudança técnica sem descrição; documento sem título): descartado, com o motivo em Issues.
// Marcos sem trecho de origem nunca passam: o SPEC exige o trecho do PDF em todo marco gerado pela IA.
// Valores em português (ex.: "alto", "homologação") são aceitos além dos valores pedidos no prompt.
public static class NoteAnalysisResponseParser
{
    // Faixa plausível para datas de marcos; fora dela é quase certamente erro de leitura da IA
    private const int MinYear = 2000;
    private const int MaxYear = 2100;

    // Tamanho máximo de um valor vindo da IA citado em Issues ou em mensagens de erro
    private const int MaxQuotedValueLength = 120;

    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy"];

    private static readonly Dictionary<string, ImpactLevel> ImpactAliases = new(StringComparer.Ordinal)
    {
        ["low"] = ImpactLevel.Low,
        ["baixo"] = ImpactLevel.Low,
        ["medium"] = ImpactLevel.Medium,
        ["medio"] = ImpactLevel.Medium,
        ["moderado"] = ImpactLevel.Medium,
        ["high"] = ImpactLevel.High,
        ["alto"] = ImpactLevel.High,
    };

    private static readonly Dictionary<string, MilestoneType> MilestoneTypeAliases = new(StringComparer.Ordinal)
    {
        ["homologation"] = MilestoneType.Homologation,
        ["homologacao"] = MilestoneType.Homologation,
        ["production"] = MilestoneType.Production,
        ["producao"] = MilestoneType.Production,
        ["mandatory"] = MilestoneType.Mandatory,
        ["obrigatoriedade"] = MilestoneType.Mandatory,
        ["obrigatorio"] = MilestoneType.Mandatory,
    };

    private static readonly Dictionary<string, DeveloperChangeKind> ChangeKindAliases = new(StringComparer.Ordinal)
    {
        ["layout"] = DeveloperChangeKind.Layout,
        ["leiaute"] = DeveloperChangeKind.Layout,
        ["field"] = DeveloperChangeKind.Field,
        ["campo"] = DeveloperChangeKind.Field,
        ["rule"] = DeveloperChangeKind.ValidationRule,
        ["regra"] = DeveloperChangeKind.ValidationRule,
        ["webservice"] = DeveloperChangeKind.WebService,
        ["servico"] = DeveloperChangeKind.WebService,
        ["schema"] = DeveloperChangeKind.Schema,
        ["other"] = DeveloperChangeKind.Other,
    };

    public static NoteAnalysisParseResult Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var text = StripMarkdownFence(json);
        using var document = ParseDocument(text);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new AnalysisFailedException("A resposta da IA não é um objeto JSON.", AnalysisFailureReason.InvalidOutput);
        }

        var issues = new List<string>();
        var content = new NoteAnalysisContent(
            RequiredText(root, "headline"),
            RequiredText(root, "summary"),
            RequiredText(root, "objective"),
            ReadImpact(root),
            OptionalText(root, "impactRationale"),
            ReadKeyPoints(root),
            ReadMilestones(root, issues),
            ReadDeveloperAnalysis(root, issues),
            ReadDocumentation(root, issues));

        return new NoteAnalysisParseResult(content, issues, text);
    }

    // Remove a cerca ```json ... ``` que alguns modelos colocam mesmo no modo JSON
    private static string StripMarkdownFence(string json)
    {
        var text = json.Trim();
        if (!text.StartsWith("```", StringComparison.Ordinal))
        {
            return text;
        }

        var firstLineEnd = text.IndexOf('\n', StringComparison.Ordinal);
        text = firstLineEnd < 0 ? string.Empty : text[(firstLineEnd + 1)..];
        if (text.EndsWith("```", StringComparison.Ordinal))
        {
            text = text[..^3];
        }

        return text.Trim();
    }

    private static JsonDocument ParseDocument(string json)
    {
        if (json.Length == 0)
        {
            throw new AnalysisFailedException("A resposta da IA veio vazia (sem JSON).", AnalysisFailureReason.InvalidOutput);
        }

        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new AnalysisFailedException(
                $"A resposta da IA não é um JSON válido: {exception.Message}",
                AnalysisFailureReason.InvalidOutput,
                exception);
        }
    }

    private static string RequiredText(JsonElement root, string name)
    {
        return OptionalText(root, name)
            ?? throw new AnalysisFailedException(
                $"A resposta da IA não tem o campo obrigatório \"{name}\" preenchido.",
                AnalysisFailureReason.InvalidOutput);
    }

    private static ImpactLevel ReadImpact(JsonElement root)
    {
        var raw = OptionalText(root, "impact");
        if (raw is not null && ImpactAliases.TryGetValue(Key(raw), out var impact))
        {
            return impact;
        }

        throw new AnalysisFailedException(
            $"A resposta da IA tem o campo \"impact\" ausente ou inválido ({Describe(Property(root, "impact"))}); esperado low, medium ou high.",
            AnalysisFailureReason.InvalidOutput);
    }

    private static List<string> ReadKeyPoints(JsonElement root)
    {
        // Pontos vazios ou que não são texto são ignorados sem aviso: não carregam informação
        return [.. Items(root, "keyPoints", null)
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()!.Trim())
            .Where(text => text.Length > 0)];
    }

    private static List<AnalyzedMilestone> ReadMilestones(JsonElement root, List<string> issues)
    {
        var milestones = new List<AnalyzedMilestone>();
        var seen = new Dictionary<(DateOnly, MilestoneType), int>();
        var position = 0;

        foreach (var item in Items(root, "milestones", issues))
        {
            position++;
            if (item.ValueKind != JsonValueKind.Object)
            {
                issues.Add($"O marco {position} foi descartado: não é um objeto JSON.");
                continue;
            }

            var reasons = new List<string>();

            var rawDate = OptionalText(item, "date");
            DateOnly date = default;
            if (rawDate is null || !TryParseDate(rawDate, out date))
            {
                reasons.Add($"data \"{Clip(rawDate)}\" inválida (esperado AAAA-MM-DD entre {MinYear} e {MaxYear})");
            }

            var rawType = OptionalText(item, "type");
            MilestoneType type = default;
            if (rawType is null || !MilestoneTypeAliases.TryGetValue(Key(rawType), out type))
            {
                reasons.Add($"tipo \"{Clip(rawType)}\" desconhecido (esperado homologation, production ou mandatory)");
            }

            var description = OptionalText(item, "description");
            if (description is null)
            {
                reasons.Add("descrição vazia");
            }

            var excerpt = OptionalText(item, "sourceExcerpt");
            if (excerpt is null)
            {
                reasons.Add("trecho de origem vazio");
            }

            if (reasons.Count > 0)
            {
                issues.Add($"O marco {position} foi descartado: {string.Join("; ", reasons)}.");
                continue;
            }

            if (seen.TryGetValue((date, type), out var original))
            {
                issues.Add($"O marco {position} foi descartado: duplicado (mesma data e tipo do marco {original}).");
                continue;
            }

            seen[(date, type)] = position;
            milestones.Add(new AnalyzedMilestone(date, type, description!, excerpt!));
        }

        return milestones;
    }

    private static DeveloperAnalysis ReadDeveloperAnalysis(JsonElement root, List<string> issues)
    {
        var section = Property(root, "developerAnalysis");
        if (section is not { ValueKind: JsonValueKind.Object } analysis)
        {
            return DeveloperAnalysis.Empty;
        }

        var changes = new List<DeveloperChange>();
        var position = 0;
        foreach (var item in Items(analysis, "changes", issues))
        {
            position++;
            var description = item.ValueKind == JsonValueKind.Object ? OptionalText(item, "description") : null;
            if (description is null)
            {
                issues.Add($"A mudança técnica {position} foi descartada: descrição vazia.");
                continue;
            }

            var rawKind = OptionalText(item, "kind");
            var kind = rawKind is not null && ChangeKindAliases.TryGetValue(Key(rawKind), out var known) ? known : DeveloperChangeKind.Other;
            changes.Add(new DeveloperChange(kind, OptionalText(item, "element"), description));
        }

        return new DeveloperAnalysis(OptionalText(analysis, "overview") ?? string.Empty, changes);
    }

    private static List<DocumentationReference> ReadDocumentation(JsonElement root, List<string> issues)
    {
        var documents = new List<DocumentationReference>();
        var position = 0;
        foreach (var item in Items(root, "documentation", issues))
        {
            position++;
            var title = item.ValueKind == JsonValueKind.Object ? OptionalText(item, "title") : null;
            if (title is null)
            {
                issues.Add($"O documento {position} foi descartado: título vazio.");
                continue;
            }

            documents.Add(new DocumentationReference(title, OptionalText(item, "description"), ReadHttpUrl(OptionalText(item, "url"))));
        }

        return documents;
    }

    // Só links http(s) absolutos: outro esquema (javascript:, file:) seria perigoso como link na página
    private static Uri? ReadHttpUrl(string? raw)
    {
        return raw is not null
            && Uri.TryCreate(raw, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)
                ? url
                : null;
    }

    private static bool TryParseDate(string raw, out DateOnly date)
    {
        return DateOnly.TryParseExact(raw, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
            && date.Year is >= MinYear and <= MaxYear;
    }

    // Itens de uma lista opcional; ausente ou null vira lista vazia; outro tipo é registrado em issues (quando informado)
    private static IEnumerable<JsonElement> Items(JsonElement parent, string name, List<string>? issues)
    {
        var property = Property(parent, name);
        if (property is not { } value || value.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            issues?.Add($"O campo \"{name}\" foi ignorado: esperado uma lista, veio {Describe(value)}.");
            return [];
        }

        return value.EnumerateArray().ToArray();
    }

    // Texto aparado, ou null quando ausente, não é texto ou está em branco
    private static string? OptionalText(JsonElement parent, string name)
    {
        var property = Property(parent, name);
        if (property is not { ValueKind: JsonValueKind.String } value)
        {
            return null;
        }

        var text = value.GetString()!.Trim();
        return text.Length == 0 ? null : text;
    }

    // Busca a propriedade pelo nome exato e, se não achar, ignorando maiúsculas
    private static JsonElement? Property(JsonElement parent, string name)
    {
        if (parent.TryGetProperty(name, out var exact))
        {
            return exact;
        }

        foreach (var property in parent.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static string Describe(JsonElement? element)
    {
        return element switch
        {
            null => "ausente",
            { ValueKind: JsonValueKind.String } value => $"\"{Clip(value.GetString())}\"",
            { } value => value.ValueKind.ToString().ToLowerInvariant(),
        };
    }

    // Encurta um valor da IA citado em mensagem (a resposta pode trazer textos longos no lugar de um código)
    private static string Clip(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= MaxQuotedValueLength)
        {
            return value ?? string.Empty;
        }

        var length = char.IsHighSurrogate(value[MaxQuotedValueLength - 1]) ? MaxQuotedValueLength - 1 : MaxQuotedValueLength;
        return value[..length] + "…";
    }

    // Chave de comparação: minúsculas e sem acentos ("Homologação" -> "homologacao")
    private static string Key(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }
}
