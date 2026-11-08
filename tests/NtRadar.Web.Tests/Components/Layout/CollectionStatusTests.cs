using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NtRadar.Web.Components.Layout;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Components.Layout;

// Indicador da coleta na barra superior: lê o ICollectionStatusSource e mostra cor + ícone + texto
public class CollectionStatusTests : BunitContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 18, 0, 0, TimeSpan.Zero);

    public CollectionStatusTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
    }

    public static TheoryData<CollectionStatusView, string, string> States => new()
    {
        { CollectionStatusView.Unknown, "unknown", "collection-status--neutral" },
        { new CollectionStatusView(Now.AddHours(-2), true, false), "healthy", "collection-status--success" },
        { new CollectionStatusView(Now.AddHours(-13), true, false), "stale", "collection-status--warning" },
        { new CollectionStatusView(Now.AddHours(-1), false, false), "failed", "collection-status--danger" },
        { new CollectionStatusView(Now.AddHours(-1), true, true), "running", "collection-status--info" },
    };

    [Theory]
    [MemberData(nameof(States))]
    public void RendersHealthAndToneClass(CollectionStatusView view, string health, string toneClass)
    {
        Services.AddSingleton<ICollectionStatusSource>(new FixedSource(view));

        IRenderedComponent<CollectionStatus> cut = Render<CollectionStatus>();

        IElement root = cut.Find(".collection-status");
        Assert.Equal(health, root.GetAttribute("data-health"));
        Assert.Contains(toneClass, root.ClassList);
        Assert.NotNull(root.QuerySelector("svg"));
        Assert.Equal(
            CollectionStatusDisplay.Describe(view, Now).Text,
            root.QuerySelector(".collection-status__text")!.TextContent.Trim());
    }

    [Fact]
    public void WithLastRun_ExposesAbsoluteDateInTitle()
    {
        Services.AddSingleton<ICollectionStatusSource>(
            new FixedSource(new CollectionStatusView(new DateTimeOffset(2026, 10, 22, 16, 5, 0, TimeSpan.Zero), true, false)));

        IRenderedComponent<CollectionStatus> cut = Render<CollectionStatus>();

        // 16:05 UTC = 13:05 em Brasília
        Assert.Equal("Última coleta em 22/10/2026 às 13:05", cut.Find(".collection-status").GetAttribute("title"));
    }

    [Fact]
    public void SourceFailure_FallsBackToUnknown()
    {
        Services.AddSingleton<ICollectionStatusSource>(new ThrowingSource());

        IRenderedComponent<CollectionStatus> cut = Render<CollectionStatus>();

        Assert.Equal("unknown", cut.Find(".collection-status").GetAttribute("data-health"));
    }

    [Fact]
    public async Task DefaultSource_ReturnsUnknown()
    {
        CollectionStatusView view = await new UnknownCollectionStatusSource().GetAsync();

        Assert.Equal(CollectionStatusView.Unknown, view);
    }

    private sealed class FixedSource(CollectionStatusView view) : ICollectionStatusSource
    {
        public Task<CollectionStatusView> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(view);
    }

    private sealed class ThrowingSource : ICollectionStatusSource
    {
        public Task<CollectionStatusView> GetAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("banco fora do ar");
    }
}
