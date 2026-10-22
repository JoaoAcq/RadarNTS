using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Tests.Entities;

// Testes da entidade Analysis (T-101): conteúdo JSON bruto, modelo de IA e impacto
public class AnalysisTests
{
    private const string Json = "{\"summary\":\"Resumo\"}";
    private static readonly Guid VersionId = Guid.NewGuid();
    private static readonly DateTimeOffset GeneratedAt = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidValues_SetsProperties()
    {
        Analysis analysis = Analysis.Create(VersionId, " gemini-2.5-flash ", Json, ImpactLevel.High, GeneratedAt);

        Assert.NotEqual(Guid.Empty, analysis.Id);
        Assert.Equal(VersionId, analysis.NoteVersionId);
        Assert.Equal("gemini-2.5-flash", analysis.AiModel);
        Assert.Equal(Json, analysis.Content);
        Assert.Equal(ImpactLevel.High, analysis.Impact);
        Assert.Equal(GeneratedAt, analysis.GeneratedAt);
    }

    [Fact]
    public void Create_EmptyNoteVersionId_Throws()
    {
        Assert.Throws<DomainException>(() => Analysis.Create(Guid.Empty, "gemini", Json, ImpactLevel.Low, GeneratedAt));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public void Create_BlankAiModel_Throws(string? aiModel)
    {
        Assert.Throws<DomainException>(() => Analysis.Create(VersionId, aiModel!, Json, ImpactLevel.Low, GeneratedAt));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    [InlineData("não é json")]
    [InlineData("{\"summary\":")]
    public void Create_BlankOrInvalidJsonContent_Throws(string? content)
    {
        Assert.Throws<DomainException>(() => Analysis.Create(VersionId, "gemini", content!, ImpactLevel.Low, GeneratedAt));
    }

    // O conteúdo precisa ser um objeto JSON (pendência do review da T-101)
    [Theory]
    [InlineData("[]")]
    [InlineData("[{\"summary\":\"Resumo\"}]")]
    [InlineData("\"texto\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("null")]
    public void Create_JsonThatIsNotAnObject_Throws(string content)
    {
        Assert.Throws<DomainException>(() => Analysis.Create(VersionId, "gemini", content, ImpactLevel.Low, GeneratedAt));
    }

    [Fact]
    public void Create_UndefinedImpact_Throws()
    {
        Assert.Throws<DomainException>(() => Analysis.Create(VersionId, "gemini", Json, (ImpactLevel)0, GeneratedAt));
    }

    [Fact]
    public void Create_DefaultGeneratedAt_Throws()
    {
        Assert.Throws<DomainException>(() => Analysis.Create(VersionId, "gemini", Json, ImpactLevel.Low, default));
    }

    // T-104 (pendência da T-103): timestamptz exige offset zero no Npgsql; o domínio normaliza para UTC
    [Fact]
    public void Create_GeneratedAtWithOffset_IsNormalizedToUtc()
    {
        DateTimeOffset local = new(2026, 10, 2, 9, 0, 0, TimeSpan.FromHours(-3));

        Analysis analysis = Analysis.Create(VersionId, "gemini", Json, ImpactLevel.Low, local);

        Assert.Equal(TimeSpan.Zero, analysis.GeneratedAt.Offset);
        Assert.Equal(new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero), analysis.GeneratedAt);
        Assert.Equal(local.UtcDateTime, analysis.GeneratedAt.UtcDateTime);
    }

    // ---------- Revisão do conteúdo (T-304: marco não verificado promovido) ----------

    [Fact]
    public void ReviseContent_ValidJsonObject_ReplacesOnlyTheContent()
    {
        Analysis analysis = Analysis.Create(VersionId, "gemini", Json, ImpactLevel.High, GeneratedAt);
        const string revised = "{\"summary\":\"Resumo\",\"unverifiedMilestones\":[]}";

        analysis.ReviseContent(revised);

        Assert.Equal(revised, analysis.Content);
        Assert.Equal("gemini", analysis.AiModel);
        Assert.Equal(ImpactLevel.High, analysis.Impact);
        Assert.Equal(GeneratedAt, analysis.GeneratedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("não é json")]
    public void ReviseContent_InvalidContent_ThrowsAndKeepsTheContent(string content)
    {
        Analysis analysis = Analysis.Create(VersionId, "gemini", Json, ImpactLevel.High, GeneratedAt);

        Assert.Throws<DomainException>(() => analysis.ReviseContent(content));
        Assert.Equal(Json, analysis.Content);
    }
}
