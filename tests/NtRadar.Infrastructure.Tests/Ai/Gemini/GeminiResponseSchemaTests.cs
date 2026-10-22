using System.Text.Json.Nodes;
using NtRadar.Application.Features.Analysis;
using NtRadar.Infrastructure.Ai.Gemini;

namespace NtRadar.Infrastructure.Tests.Ai.Gemini;

// Revisão da T-302: o responseSchema enviado ao Gemini e as chaves lidas pelo NoteAnalysisResponseParser não podem divergir.
// Gera um JSON a partir do próprio schema (todas as propriedades, um item por lista) e confere que o parser aproveita tudo
public sealed class GeminiResponseSchemaTests
{
    [Fact]
    public void AnInstanceGeneratedFromTheSchema_IsFullyReadByTheParser()
    {
        var json = Instance(GeminiResponseSchema.Create(), propertyName: null, enumIndex: 0).ToJsonString();

        var result = NoteAnalysisResponseParser.Parse(json);
        var content = result.Content;

        Assert.Empty(result.Issues);
        Assert.NotNull(content.ImpactRationale);
        Assert.Single(content.KeyPoints);
        Assert.Single(content.Milestones);
        Assert.NotEmpty(content.DeveloperAnalysis.Overview);
        var change = Assert.Single(content.DeveloperAnalysis.Changes);
        Assert.NotNull(change.Element);
        var document = Assert.Single(content.Documentation);
        Assert.NotNull(document.Description);
        Assert.NotNull(document.Url);
    }

    // Cada valor de enum do schema precisa ser reconhecido pelo parser (nenhum cai em "desconhecido" ou em Other por engano)
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void EveryEnumValueOfTheSchema_IsAcceptedByTheParser(int enumIndex)
    {
        var json = Instance(GeminiResponseSchema.Create(), propertyName: null, enumIndex).ToJsonString();

        var result = NoteAnalysisResponseParser.Parse(json);

        Assert.Empty(result.Issues);
        Assert.Single(result.Content.Milestones);
        var change = Assert.Single(result.Content.DeveloperAnalysis.Changes);
        var kinds = KindValues(GeminiResponseSchema.Create());
        var kindValue = kinds[Math.Min(enumIndex, kinds.Length - 1)];
        Assert.Equal(kindValue == "other", change.Kind == DeveloperChangeKind.Other);
    }

    [Fact]
    public void TheSchemaRequiresEveryMilestoneFieldTheParserNeeds()
    {
        var milestone = GeminiResponseSchema.Create()["properties"]!["milestones"]!["items"]!;
        var required = milestone["required"]!.AsArray().Select(node => node!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);

        Assert.True(required.SetEquals(["date", "type", "description", "sourceExcerpt"]));
    }

    // Valor de exemplo para um nó do schema; enumIndex escolhe o valor do enum (limitado ao último)
    private static JsonNode Instance(JsonNode schema, string? propertyName, int enumIndex)
    {
        var type = schema["type"]!.GetValue<string>();
        switch (type)
        {
            case "OBJECT":
                var instance = new JsonObject();
                foreach (var (name, child) in schema["properties"]!.AsObject())
                {
                    instance[name] = Instance(child!, name, enumIndex);
                }

                return instance;
            case "ARRAY":
                return new JsonArray(Instance(schema["items"]!, propertyName, enumIndex));
            case "STRING" when schema["enum"] is JsonArray values:
                return JsonValue.Create(values[Math.Min(enumIndex, values.Count - 1)]!.GetValue<string>());
            case "STRING":
                return JsonValue.Create(propertyName switch
                {
                    "date" => "2026-11-03",
                    "url" => "https://www.example.org/documento.pdf",
                    _ => $"valor de {propertyName}",
                });
            default:
                throw new InvalidOperationException($"Tipo de schema não previsto: {type}");
        }
    }

    private static string[] KindValues(JsonObject schema)
    {
        var kind = schema["properties"]!["developerAnalysis"]!["properties"]!["changes"]!["items"]!["properties"]!["kind"]!;
        return [.. kind["enum"]!.AsArray().Select(node => node!.GetValue<string>())];
    }
}
