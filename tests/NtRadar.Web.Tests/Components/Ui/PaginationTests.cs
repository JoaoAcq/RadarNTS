using Bunit;
using NtRadar.Web.Components.Ui;

namespace NtRadar.Web.Tests.Components.Ui;

// Paginação por links: números com reticências, atual marcada e nada com uma página só
public class PaginationTests : BunitContext
{
    private IRenderedComponent<Pagination> RenderPagination(int page, int totalPages) =>
        Render<Pagination>(parameters => parameters
            .Add(p => p.Page, page)
            .Add(p => p.TotalPages, totalPages)
            .Add(p => p.UrlFor, number => $"/x?p={number}"));

    [Fact]
    public void SinglePage_RendersNothing() => Assert.Empty(RenderPagination(1, 1).Markup.Trim());

    [Theory]
    [InlineData(1, 10, "1 2 … 10")]
    [InlineData(5, 10, "1 … 4 5 6 … 10")]
    [InlineData(10, 10, "1 … 9 10")]
    [InlineData(2, 3, "1 2 3")]
    public void Numbers_ShowEdgesAndNeighboursWithEllipses(int page, int total, string expected)
    {
        IRenderedComponent<Pagination> cut = RenderPagination(page, total);

        string text = string.Join(' ', cut.FindAll(".pagination__pages li").Select(li => li.TextContent.Trim()));
        Assert.Equal(expected, text);
        Assert.Equal(page.ToString(), cut.Find("[aria-current='page']").TextContent.Trim());
    }

    [Fact]
    public void LastPage_DisablesNext()
    {
        IRenderedComponent<Pagination> cut = RenderPagination(3, 3);

        Assert.Empty(cut.FindAll("a[rel='next']"));
        Assert.Equal("true", cut.Find(".pagination__next").GetAttribute("aria-disabled"));
        Assert.Equal("/x?p=2", cut.Find("a[rel='prev']").GetAttribute("href"));
    }
}
