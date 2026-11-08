using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Enums;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Presentation;

// Estado da lista de Notas Técnicas na URL: leitura tolerante e geração de links sem valores padrão
public class NoteListFiltersTests
{
    private static NoteListFilters Parse(
        string? q = null, string? categoria = null, string? impacto = null, string? analise = null,
        string? acompanhamento = null, string? ordem = null, string? pagina = null) =>
        NoteListFilters.Parse(q, categoria, impacto, analise, acompanhamento, ordem, pagina);

    [Fact]
    public void Parse_NothingInformed_UsesDefaults()
    {
        NoteListFilters filters = Parse();

        Assert.Null(filters.Text);
        Assert.Null(filters.Category);
        Assert.Null(filters.Impact);
        Assert.Null(filters.AnalysisStatus);
        Assert.Null(filters.Tracking);
        Assert.Equal(TechnicalNoteOrder.Recent, filters.Order);
        Assert.Equal(1, filters.Page);
        Assert.False(filters.HasActiveFilters);
        Assert.Equal(0, filters.ActiveCount);
    }

    [Fact]
    public void Parse_TrimsTextAndCutsAtMaxLength()
    {
        Assert.Equal("ficha", Parse(q: "  ficha  ").Text);
        Assert.Null(Parse(q: "   ").Text);
        Assert.Equal(TechnicalNoteSearchQuery.MaxTextLength, Parse(q: new string('a', 500)).Text!.Length);
    }

    [Theory]
    [InlineData("cte", "CTE")]
    [InlineData(" NFE ", "NFE")]
    [InlineData("lixo", null)]
    [InlineData("", null)]
    public void Parse_Category(string value, string? expected) => Assert.Equal(expected, Parse(categoria: value).Category);

    [Theory]
    [InlineData("alto", ImpactLevel.High)]
    [InlineData("medio", ImpactLevel.Medium)]
    [InlineData("BAIXO", ImpactLevel.Low)]
    [InlineData("lixo", null)]
    public void Parse_Impact(string value, ImpactLevel? expected) => Assert.Equal(expected, Parse(impacto: value).Impact);

    [Theory]
    [InlineData("pendente", AnalysisStatus.Pending)]
    [InlineData("analisando", AnalysisStatus.InProgress)]
    [InlineData("concluida", AnalysisStatus.Completed)]
    [InlineData("falhou", AnalysisStatus.Failed)]
    [InlineData("lixo", null)]
    public void Parse_AnalysisStatus(string value, AnalysisStatus? expected) =>
        Assert.Equal(expected, Parse(analise: value).AnalysisStatus);

    [Theory]
    [InlineData("nao-iniciada", TrackingStatus.NotStarted)]
    [InlineData("em-andamento", TrackingStatus.InProgress)]
    [InlineData("implementada", TrackingStatus.Implemented)]
    [InlineData("sem-necessidade", TrackingStatus.NotApplicable)]
    [InlineData("lixo", null)]
    public void Parse_Tracking(string value, TrackingStatus? expected) =>
        Assert.Equal(expected, Parse(acompanhamento: value).Tracking);

    [Theory]
    [InlineData("recentes", TechnicalNoteOrder.Recent)]
    [InlineData("numero", TechnicalNoteOrder.Number)]
    [InlineData("lixo", TechnicalNoteOrder.Recent)]
    public void Parse_Order(string value, TechnicalNoteOrder expected) => Assert.Equal(expected, Parse(ordem: value).Order);

    [Theory]
    [InlineData("3", 3)]
    [InlineData("0", 1)]
    [InlineData("-2", 1)]
    [InlineData("abc", 1)]
    [InlineData("99999999999", 1)]
    [InlineData("2147483647", NoteListFilters.MaxPage)]
    [InlineData("10001", NoteListFilters.MaxPage)]
    [InlineData("10000", 10_000)]
    public void Parse_Page(string value, int expected) => Assert.Equal(expected, Parse(pagina: value).Page);

    [Fact]
    public void ActiveCount_CountsFiltersButNotOrderOrPage()
    {
        NoteListFilters filters = Parse(q: "x", categoria: "cte", impacto: "alto", ordem: "numero", pagina: "2");

        Assert.Equal(3, filters.ActiveCount);
        Assert.True(filters.HasActiveFilters);
    }

    [Fact]
    public void ToUrl_Defaults_IsJustThePath() => Assert.Equal("/notas", NoteListFilters.Default.ToUrl());

    [Fact]
    public void ToUrl_SerializesOnlyNonDefaultValuesAndEscapesText()
    {
        NoteListFilters filters = Parse(
            q: "Ficha técnica & CT-e", categoria: "cte", impacto: "alto", analise: "concluida",
            acompanhamento: "em-andamento", ordem: "numero", pagina: "3");

        Assert.Equal(
            "/notas?q=Ficha%20t%C3%A9cnica%20%26%20CT-e&categoria=CTE&impacto=alto&analise=concluida&acompanhamento=em-andamento&ordem=numero&pagina=3",
            filters.ToUrl());
    }

    [Fact]
    public void ToUrl_RoundTripsThroughParse()
    {
        NoteListFilters filters = Parse(q: "abc", categoria: "mdfe", analise: "falhou", ordem: "numero", pagina: "2");

        NoteListFilters again = Parse(
            "abc", filters.CategoryValue, filters.ImpactValue, filters.AnalysisValue,
            filters.TrackingValue, filters.OrderValue, filters.Page.ToString());

        Assert.Equal(filters, again);
    }

    [Fact]
    public void WithPage_KeepsFiltersAndPageOneIsOmitted()
    {
        NoteListFilters filters = Parse(categoria: "cte", pagina: "4");

        Assert.Equal("/notas?categoria=CTE&pagina=2", filters.WithPage(2).ToUrl());
        Assert.Equal("/notas?categoria=CTE", filters.WithPage(1).ToUrl());
    }

    [Fact]
    public void Cleared_RemovesFiltersButKeepsOrder()
    {
        NoteListFilters filters = Parse(q: "x", categoria: "cte", ordem: "numero", pagina: "3");

        Assert.Equal("/notas?ordem=numero", filters.Cleared().ToUrl());
    }
}
