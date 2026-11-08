using AngleSharp.Dom;
using Bunit;
using NtRadar.Application.Features.Timeline;
using NtRadar.Domain.Enums;
using NtRadar.Web.Components.Milestones;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Milestones;

// Faixa "Próximos marcos" do Radar: marcos vigentes mais próximos, cada um levando à NT
public class UpcomingMilestonesTests : BunitContext
{
    private IRenderedComponent<UpcomingMilestones> RenderStrip(IReadOnlyList<TimelineItemDto> items) =>
        Render<UpcomingMilestones>(parameters => parameters.Add(p => p.Items, items));

    [Fact]
    public void RendersOneItemPerMilestone_InOrder()
    {
        IRenderedComponent<UpcomingMilestones> cut = RenderStrip(
        [
            RadarTestData.Milestone(new DateOnly(2026, 10, 13), 5, number: "2026.004"),
            RadarTestData.Milestone(new DateOnly(2026, 11, 16), 39, MilestoneType.Production, number: "2026.010"),
        ]);

        IReadOnlyList<IElement> items = cut.FindAll("li.upcoming__item");
        Assert.Equal(2, items.Count);
        Assert.Contains("2026.004", items[0].TextContent);
        Assert.Contains("2026.010", items[1].TextContent);
    }

    [Fact]
    public void Item_ShowsDateTypeBadgeCountdownAndLinksToNote()
    {
        Guid noteId = Guid.NewGuid();
        IRenderedComponent<UpcomingMilestones> cut = RenderStrip(
            [RadarTestData.Milestone(new DateOnly(2026, 10, 13), 5, MilestoneType.Mandatory, noteId: noteId)]);

        IElement item = cut.Find("li.upcoming__item");
        IElement link = item.QuerySelector("a")!;
        Assert.Equal($"/notas/{noteId}", link.GetAttribute("href"));
        Assert.Equal("13/10/2026", item.QuerySelector("time")!.TextContent.Trim());
        Assert.Equal("2026-10-13", item.QuerySelector("time")!.GetAttribute("datetime"));

        IElement type = item.QuerySelector(".upcoming__type")!;
        Assert.Equal("Obrigatoriedade", type.TextContent.Trim());
        Assert.Contains("badge--mandatory", type.ClassList);

        IElement countdown = item.QuerySelector(".upcoming__countdown")!;
        Assert.Equal("em 5 dias", countdown.TextContent.Trim());
        Assert.Contains("badge--danger", countdown.ClassList);

        Assert.Contains("CT-e", item.TextContent);
        Assert.Contains("Nota Técnica 2026.004 v1.00", item.TextContent);
        Assert.Contains("Descrição do marco da NT 2026.004", item.TextContent);
    }

    [Theory]
    [InlineData(0, "hoje", "badge--danger")]
    [InlineData(12, "em 12 dias", "badge--warning")]
    [InlineData(40, "em 40 dias", "badge--neutral")]
    public void Countdown_ToneFollowsUrgency(int days, string text, string toneClass)
    {
        IRenderedComponent<UpcomingMilestones> cut = RenderStrip(
            [RadarTestData.Milestone(new DateOnly(2026, 10, 8).AddDays(days), days)]);

        IElement countdown = cut.Find(".upcoming__countdown");
        Assert.Equal(text, countdown.TextContent.Trim());
        Assert.Contains(toneClass, countdown.ClassList);
    }

    [Fact]
    public void Empty_ShowsFriendlyMessage()
    {
        IRenderedComponent<UpcomingMilestones> cut = RenderStrip([]);

        Assert.Empty(cut.FindAll("li.upcoming__item"));
        Assert.Contains("Nenhum marco vigente", cut.Find(".upcoming__empty").TextContent);
    }
}
