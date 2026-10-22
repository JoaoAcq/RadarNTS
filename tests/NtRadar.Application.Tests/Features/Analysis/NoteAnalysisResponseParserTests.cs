using NtRadar.Application.Features.Analysis;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Features.Analysis;

// Validação pura da saída da IA (T-302): item inválido é descartado com motivo; JSON inválido vira AnalysisFailedException
public sealed class NoteAnalysisResponseParserTests
{
    private const string ValidJson = """
        {
          "headline": "Novo grupo de totais na NF-e",
          "summary": "A NT cria um grupo de totais e novas regras de validação.",
          "objective": "Padronizar o cálculo dos totais.",
          "impact": "high",
          "impactRationale": "Altera o leiaute e rejeita notas antigas.",
          "keyPoints": ["Novo grupo de totais", "  ", "Nova regra de rejeição"],
          "milestones": [
            {
              "date": "2026-11-03",
              "type": "homologation",
              "description": "Início dos testes em homologação",
              "sourceExcerpt": "Ambiente de homologação: 03/11/2026"
            },
            {
              "date": "2027-02-01",
              "type": "production",
              "description": "Entrada em produção",
              "sourceExcerpt": "Ambiente de produção: 01/02/2027"
            }
          ],
          "developerAnalysis": {
            "overview": "Ajustar a geração do XML e as validações.",
            "changes": [
              { "kind": "field", "element": "vTotTrib", "description": "Novo campo obrigatório." },
              { "kind": "rule", "element": "Regra 123", "description": "Rejeita valor divergente." }
            ]
          },
          "documentation": [
            { "title": "Pacote de schemas", "description": "Schemas XML da versão 1.00.", "url": "https://www.example.org/schemas.zip" }
          ]
        }
        """;

    [Fact]
    public void Parse_ValidJson_ReturnsTheTypedContent()
    {
        var result = NoteAnalysisResponseParser.Parse(ValidJson);
        var content = result.Content;

        Assert.Equal("Novo grupo de totais na NF-e", content.Headline);
        Assert.Equal("A NT cria um grupo de totais e novas regras de validação.", content.Summary);
        Assert.Equal("Padronizar o cálculo dos totais.", content.Objective);
        Assert.Equal(ImpactLevel.High, content.Impact);
        Assert.Equal("Altera o leiaute e rejeita notas antigas.", content.ImpactRationale);
        Assert.Equal(["Novo grupo de totais", "Nova regra de rejeição"], content.KeyPoints);

        Assert.Equal(2, content.Milestones.Count);
        var homologation = content.Milestones[0];
        Assert.Equal(new DateOnly(2026, 11, 3), homologation.Date);
        Assert.Equal(MilestoneType.Homologation, homologation.Type);
        Assert.Equal("Início dos testes em homologação", homologation.Description);
        Assert.Equal("Ambiente de homologação: 03/11/2026", homologation.SourceExcerpt);
        Assert.Equal(MilestoneType.Production, content.Milestones[1].Type);

        Assert.Equal("Ajustar a geração do XML e as validações.", content.DeveloperAnalysis.Overview);
        Assert.Equal(2, content.DeveloperAnalysis.Changes.Count);
        Assert.Equal(DeveloperChangeKind.Field, content.DeveloperAnalysis.Changes[0].Kind);
        Assert.Equal("vTotTrib", content.DeveloperAnalysis.Changes[0].Element);
        Assert.Equal(DeveloperChangeKind.ValidationRule, content.DeveloperAnalysis.Changes[1].Kind);

        var document = Assert.Single(content.Documentation);
        Assert.Equal("Pacote de schemas", document.Title);
        Assert.Equal(new Uri("https://www.example.org/schemas.zip"), document.Url);

        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Parse_JsonWrappedInMarkdownFence_IsAccepted()
    {
        var result = NoteAnalysisResponseParser.Parse("```json\n" + ValidJson + "\n```");

        Assert.Equal(ImpactLevel.High, result.Content.Impact);
        Assert.Equal(ValidJson.Trim(), result.Json);
    }

    [Theory]
    [InlineData("")]
    [InlineData("não é json")]
    [InlineData("{ \"summary\": ")]
    [InlineData("[1, 2, 3]")]
    public void Parse_MalformedOrNonObjectJson_ThrowsAnalysisFailed(string json)
    {
        var exception = Assert.Throws<AnalysisFailedException>(() => NoteAnalysisResponseParser.Parse(json));

        Assert.Equal(AnalysisFailureReason.InvalidOutput, exception.Reason);
        Assert.Contains("JSON", exception.Message);
    }

    [Theory]
    [InlineData("headline")]
    [InlineData("summary")]
    [InlineData("objective")]
    public void Parse_MissingRequiredText_ThrowsAnalysisFailed(string property)
    {
        var json = ValidJson.Replace($"\"{property}\":", $"\"ignored_{property}\":", StringComparison.Ordinal);

        var exception = Assert.Throws<AnalysisFailedException>(() => NoteAnalysisResponseParser.Parse(json));

        Assert.Equal(AnalysisFailureReason.InvalidOutput, exception.Reason);
        Assert.Contains(property, exception.Message);
    }

    [Theory]
    [InlineData("\"enorme\"")]
    [InlineData("3")]
    [InlineData("null")]
    public void Parse_InvalidImpact_ThrowsAnalysisFailed(string impact)
    {
        var json = ValidJson.Replace("\"impact\": \"high\"", $"\"impact\": {impact}", StringComparison.Ordinal);

        var exception = Assert.Throws<AnalysisFailedException>(() => NoteAnalysisResponseParser.Parse(json));

        Assert.Contains("impact", exception.Message);
    }

    [Theory]
    [InlineData("baixo", ImpactLevel.Low)]
    [InlineData("Médio", ImpactLevel.Medium)]
    [InlineData("medium", ImpactLevel.Medium)]
    [InlineData("ALTO", ImpactLevel.High)]
    public void Parse_AcceptsImpactAliases(string impact, ImpactLevel expected)
    {
        var json = ValidJson.Replace("\"impact\": \"high\"", $"\"impact\": \"{impact}\"", StringComparison.Ordinal);

        Assert.Equal(expected, NoteAnalysisResponseParser.Parse(json).Content.Impact);
    }

    [Theory]
    [InlineData("03/11/2026")]
    [InlineData("2026-11-03")]
    public void Parse_AcceptsIsoAndBrazilianDates(string date)
    {
        var json = MilestoneJson(date, "homologation", "Homologação", "Trecho");

        var milestone = Assert.Single(NoteAnalysisResponseParser.Parse(json).Content.Milestones);
        Assert.Equal(new DateOnly(2026, 11, 3), milestone.Date);
    }

    [Theory]
    [InlineData("2026-02-30")]
    [InlineData("novembro de 2026")]
    [InlineData("")]
    [InlineData("1899-01-01")]
    public void Parse_MilestoneWithInvalidDate_IsDroppedWithReason(string date)
    {
        var result = NoteAnalysisResponseParser.Parse(MilestoneJson(date, "production", "Produção", "Trecho"));

        Assert.Empty(result.Content.Milestones);
        var issue = Assert.Single(result.Issues);
        Assert.Contains("data", issue);
        Assert.Contains("marco 1", issue);
    }

    [Fact]
    public void Parse_MilestoneWithUnknownType_IsDroppedWithReason()
    {
        var result = NoteAnalysisResponseParser.Parse(MilestoneJson("2026-11-03", "piloto", "Piloto", "Trecho"));

        Assert.Empty(result.Content.Milestones);
        Assert.Contains("piloto", Assert.Single(result.Issues));
    }

    [Theory]
    [InlineData("homologacao", MilestoneType.Homologation)]
    [InlineData("Homologação", MilestoneType.Homologation)]
    [InlineData("produção", MilestoneType.Production)]
    [InlineData("obrigatoriedade", MilestoneType.Mandatory)]
    [InlineData("MANDATORY", MilestoneType.Mandatory)]
    public void Parse_AcceptsMilestoneTypeAliases(string type, MilestoneType expected)
    {
        var milestone = Assert.Single(NoteAnalysisResponseParser.Parse(MilestoneJson("2026-11-03", type, "Marco", "Trecho")).Content.Milestones);

        Assert.Equal(expected, milestone.Type);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_MilestoneWithEmptySourceExcerpt_IsDroppedWithReason(string excerpt)
    {
        var result = NoteAnalysisResponseParser.Parse(MilestoneJson("2026-11-03", "production", "Produção", excerpt));

        Assert.Empty(result.Content.Milestones);
        Assert.Contains("trecho de origem", Assert.Single(result.Issues));
    }

    [Fact]
    public void Parse_MilestoneWithEmptyDescription_IsDroppedWithReason()
    {
        var result = NoteAnalysisResponseParser.Parse(MilestoneJson("2026-11-03", "production", " ", "Trecho"));

        Assert.Empty(result.Content.Milestones);
        Assert.Contains("descrição", Assert.Single(result.Issues));
    }

    [Fact]
    public void Parse_DuplicateMilestone_KeepsTheFirstAndReportsTheRest()
    {
        var json = BaseJsonWith("""
            "milestones": [
              { "date": "2026-11-03", "type": "production", "description": "A", "sourceExcerpt": "Trecho A" },
              { "date": "2026-11-03", "type": "produção", "description": "B", "sourceExcerpt": "Trecho B" }
            ]
            """);

        var result = NoteAnalysisResponseParser.Parse(json);

        Assert.Equal("A", Assert.Single(result.Content.Milestones).Description);
        Assert.Contains("duplicado", Assert.Single(result.Issues));
    }

    [Fact]
    public void Parse_KeepsValidMilestonesWhenOthersAreDropped()
    {
        var json = BaseJsonWith("""
            "milestones": [
              { "date": "2026-13-01", "type": "production", "description": "A", "sourceExcerpt": "Trecho A" },
              { "date": "2027-01-10", "type": "mandatory", "description": "B", "sourceExcerpt": "Trecho B" },
              "texto solto"
            ]
            """);

        var result = NoteAnalysisResponseParser.Parse(json);

        Assert.Equal(MilestoneType.Mandatory, Assert.Single(result.Content.Milestones).Type);
        Assert.Equal(2, result.Issues.Count);
        Assert.Contains(result.Issues, issue => issue.Contains("marco 3", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_WithoutOptionalSections_ReturnsEmptyCollections()
    {
        const string json = """
            { "headline": "T", "summary": "S", "objective": "O", "impact": "low" }
            """;

        var content = NoteAnalysisResponseParser.Parse(json).Content;

        Assert.Empty(content.KeyPoints);
        Assert.Empty(content.Milestones);
        Assert.Empty(content.Documentation);
        Assert.Equal(string.Empty, content.DeveloperAnalysis.Overview);
        Assert.Empty(content.DeveloperAnalysis.Changes);
        Assert.Null(content.ImpactRationale);
    }

    [Fact]
    public void Parse_DeveloperChangeWithUnknownKind_BecomesOtherAndBlankChangesAreDropped()
    {
        var json = BaseJsonWith("""
            "developerAnalysis": {
              "overview": "Visão",
              "changes": [
                { "kind": "banco", "element": "", "description": "Criar coluna." },
                { "kind": "field", "element": "x", "description": " " }
              ]
            }
            """);

        var result = NoteAnalysisResponseParser.Parse(json);

        var change = Assert.Single(result.Content.DeveloperAnalysis.Changes);
        Assert.Equal(DeveloperChangeKind.Other, change.Kind);
        Assert.Null(change.Element);
        Assert.Single(result.Issues);
    }

    [Fact]
    public void Parse_DocumentationWithoutHttpUrl_KeepsTheItemWithoutLink()
    {
        var json = BaseJsonWith("""
            "documentation": [
              { "title": "Manual", "description": "Seção 4.", "url": "javascript:alert(1)" },
              { "title": " ", "description": "Sem título" }
            ]
            """);

        var result = NoteAnalysisResponseParser.Parse(json);

        var document = Assert.Single(result.Content.Documentation);
        Assert.Equal("Manual", document.Title);
        Assert.Null(document.Url);
        Assert.Single(result.Issues);
    }

    // Revisão da T-302: valores vindos da IA são encurtados nas mensagens
    [Fact]
    public void Parse_LongInvalidValuesAreClippedInIssues()
    {
        var result = NoteAnalysisResponseParser.Parse(MilestoneJson("2026-11-03", new string('x', 500), "Marco", "Trecho"));

        var issue = Assert.Single(result.Issues);
        Assert.DoesNotContain(new string('x', 121), issue);
        Assert.Contains(new string('x', 120) + "…", issue);
    }

    [Fact]
    public void Parse_LongInvalidImpactIsClippedInTheExceptionMessage()
    {
        var json = ValidJson.Replace("\"impact\": \"high\"", $"\"impact\": \"{new string('y', 500)}\"", StringComparison.Ordinal);

        var exception = Assert.Throws<AnalysisFailedException>(() => NoteAnalysisResponseParser.Parse(json));

        Assert.DoesNotContain(new string('y', 121), exception.Message);
    }

    private static string MilestoneJson(string date, string type, string description, string excerpt)
    {
        return BaseJsonWith($$"""
            "milestones": [
              { "date": "{{date}}", "type": "{{type}}", "description": "{{description}}", "sourceExcerpt": "{{excerpt}}" }
            ]
            """);
    }

    private static string BaseJsonWith(string section)
    {
        return "{ \"headline\": \"T\", \"summary\": \"S\", \"objective\": \"O\", \"impact\": \"medium\", " + section + " }";
    }
}
