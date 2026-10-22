using System.Text.Json.Nodes;

namespace NtRadar.Infrastructure.Ai.Gemini;

// responseSchema do Gemini (subconjunto do OpenAPI) espelhando o JSON pedido em NoteAnalysisPrompt e lido por
// NoteAnalysisResponseParser. O schema restringe a forma e os valores de enum; datas e trechos continuam validados na Application
internal static class GeminiResponseSchema
{
    // Um objeto novo por chamada: um JsonNode só pode ter um pai
    public static JsonObject Create()
    {
        return ObjectSchema(
            new()
            {
                ["headline"] = StringSchema("Título curto da mudança, até 12 palavras."),
                ["summary"] = StringSchema("A NT em poucas palavras, até 2 frases."),
                ["objective"] = StringSchema("Objetivo da NT."),
                ["impact"] = EnumSchema("Impacto para quem desenvolve software fiscal.", "low", "medium", "high"),
                ["impactRationale"] = StringSchema("Justificativa do impacto, uma frase."),
                ["keyPoints"] = ArraySchema(StringSchema("Ponto principal.")),
                ["milestones"] = ArraySchema(ObjectSchema(
                    new()
                    {
                        ["date"] = StringSchema("Data no formato AAAA-MM-DD."),
                        ["type"] = EnumSchema("Tipo do marco.", "homologation", "production", "mandatory"),
                        ["description"] = StringSchema("Descrição curta do marco."),
                        ["sourceExcerpt"] = StringSchema("Trecho copiado literalmente do texto da NT de onde a data saiu."),
                    },
                    "date", "type", "description", "sourceExcerpt")),
                ["developerAnalysis"] = ObjectSchema(
                    new()
                    {
                        ["overview"] = StringSchema("O que a equipe de desenvolvimento precisa fazer."),
                        ["changes"] = ArraySchema(ObjectSchema(
                            new()
                            {
                                ["kind"] = EnumSchema("Tipo da mudança.", "layout", "field", "rule", "webservice", "schema", "other"),
                                ["element"] = StringSchema("Nome do campo, grupo, regra ou serviço; vazio se não houver."),
                                ["description"] = StringSchema("O que muda."),
                            },
                            "kind", "element", "description")),
                    },
                    "overview", "changes"),
                ["documentation"] = ArraySchema(ObjectSchema(
                    new()
                    {
                        ["title"] = StringSchema("Nome do documento."),
                        ["description"] = StringSchema("Do que trata."),
                        ["url"] = StringSchema("Endereço, somente se aparecer no texto."),
                    },
                    "title", "description")),
            },
            "headline", "summary", "objective", "impact", "impactRationale", "keyPoints", "milestones", "developerAnalysis", "documentation");
    }

    private static JsonObject ObjectSchema(Dictionary<string, JsonNode> properties, params string[] required)
    {
        var props = new JsonObject();
        var ordering = new JsonArray();
        foreach (var (name, schema) in properties)
        {
            props[name] = schema;
            ordering.Add(name);
        }

        return new JsonObject
        {
            ["type"] = "OBJECT",
            ["properties"] = props,
            ["required"] = new JsonArray([.. required.Select(name => (JsonNode)JsonValue.Create(name))]),
            ["propertyOrdering"] = ordering,
        };
    }

    private static JsonObject ArraySchema(JsonNode items)
    {
        return new JsonObject { ["type"] = "ARRAY", ["items"] = items };
    }

    private static JsonObject StringSchema(string description)
    {
        return new JsonObject { ["type"] = "STRING", ["description"] = description };
    }

    private static JsonObject EnumSchema(string description, params string[] values)
    {
        return new JsonObject
        {
            ["type"] = "STRING",
            ["description"] = description,
            ["enum"] = new JsonArray([.. values.Select(value => (JsonNode)JsonValue.Create(value))]),
        };
    }
}
