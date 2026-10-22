using NtRadar.Application.Features.Collection;

namespace NtRadar.Application.Tests.Features.Collection;

// Testes do DTO da publicação coletada pelos scrapers
public class CollectedPublicationTests
{
    private static CollectedPublication CreatePublication(string? version = "1.10")
    {
        return new CollectedPublication(
            Number: "2026.007",
            Version: version,
            PublishedOn: new DateOnly(2026, 10, 1),
            PdfUrl: new Uri("https://example.com/nt-2026-007.pdf"),
            CategoryCode: "NFE",
            Title: "Nota Técnica 2026.007");
    }

    [Fact]
    public void Equals_SameValues_AreEqual()
    {
        Assert.Equal(CreatePublication(), CreatePublication());
    }

    [Fact]
    public void Version_CanBeNull()
    {
        CollectedPublication publication = CreatePublication(version: null);

        Assert.Null(publication.Version);
    }
}
