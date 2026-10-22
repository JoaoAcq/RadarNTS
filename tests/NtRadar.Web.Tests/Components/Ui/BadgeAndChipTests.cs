using AngleSharp.Dom;
using Bunit;
using NtRadar.Domain.Enums;
using NtRadar.Web.Components.Ui;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Components.Ui;

public class BadgeAndChipTests : BunitContext
{
    [Theory]
    [InlineData(Tone.Neutral, "badge--neutral")]
    [InlineData(Tone.Primary, "badge--primary")]
    [InlineData(Tone.Accent, "badge--accent")]
    [InlineData(Tone.Info, "badge--info")]
    [InlineData(Tone.Success, "badge--success")]
    [InlineData(Tone.Warning, "badge--warning")]
    [InlineData(Tone.Danger, "badge--danger")]
    [InlineData(Tone.Homologation, "badge--homologation")]
    [InlineData(Tone.Production, "badge--production")]
    [InlineData(Tone.Mandatory, "badge--mandatory")]
    public void Badge_ToneSetsClass(Tone tone, string expectedClass)
    {
        IRenderedComponent<Badge> cut = Render<Badge>(parameters => parameters
            .Add(p => p.Tone, tone)
            .Add(p => p.Icon, "info")
            .Add(p => p.Text, "Rótulo"));

        IElement badge = cut.Find(".badge");
        Assert.True(badge.ClassList.Contains(expectedClass));
        Assert.Equal("Rótulo", badge.TextContent.Trim());
    }

    [Fact]
    public void Badge_AlwaysHasIconAndText()
    {
        IRenderedComponent<Badge> cut = Render<Badge>(parameters => parameters
            .Add(p => p.Icon, "clock")
            .Add(p => p.Text, "Na fila"));

        Assert.Single(cut.FindAll(".badge > svg.icon"));
        Assert.Equal("Na fila", cut.Find(".badge__text").TextContent);
    }

    [Fact]
    public void Badge_FromDisplayLabel_UsesTextIconAndTone()
    {
        IRenderedComponent<Badge> cut = Render<Badge>(parameters => parameters
            .Add(p => p.Label, DisplayLabels.For(ImpactLevel.High)));

        IElement badge = cut.Find(".badge");
        Assert.True(badge.ClassList.Contains("badge--danger"));
        Assert.Equal("Impacto alto", cut.Find(".badge__text").TextContent);
        Assert.Single(cut.FindAll("svg.icon"));
    }

    [Fact]
    public void Badge_ExplicitParametersWinOverLabel()
    {
        IRenderedComponent<Badge> cut = Render<Badge>(parameters => parameters
            .Add(p => p.Label, DisplayLabels.For(ImpactLevel.High))
            .Add(p => p.Tone, Tone.Info)
            .Add(p => p.Text, "Outro texto"));

        IElement badge = cut.Find(".badge");
        Assert.True(badge.ClassList.Contains("badge--info"));
        Assert.False(badge.ClassList.Contains("badge--danger"));
        Assert.Equal("Outro texto", cut.Find(".badge__text").TextContent);
    }

    [Fact]
    public void Badge_WithoutToneOrLabel_IsNeutral()
    {
        IRenderedComponent<Badge> cut = Render<Badge>(parameters => parameters
            .Add(p => p.Icon, "info")
            .Add(p => p.Text, "Rótulo"));

        Assert.True(cut.Find(".badge").ClassList.Contains("badge--neutral"));
    }

    [Fact]
    public void Chip_DefaultIsStaticSpan()
    {
        IRenderedComponent<Chip> cut = Render<Chip>(parameters => parameters.Add(p => p.Text, "CT-e"));

        IElement chip = cut.Find("span.chip");
        Assert.Equal("CT-e", chip.TextContent.Trim());
        Assert.False(chip.ClassList.Contains("chip--selected"));
    }

    [Fact]
    public void Chip_Selected_SetsClass()
    {
        IRenderedComponent<Chip> cut = Render<Chip>(parameters => parameters
            .Add(p => p.Text, "NF-e/NFC-e")
            .Add(p => p.Selected, true));

        Assert.True(cut.Find(".chip").ClassList.Contains("chip--selected"));
    }

    [Fact]
    public void Chip_WithHref_RendersLinkWithAriaCurrentWhenSelected()
    {
        IRenderedComponent<Chip> cut = Render<Chip>(parameters => parameters
            .Add(p => p.Text, "MDF-e")
            .Add(p => p.Href, "notas?categoria=MDFE")
            .Add(p => p.Selected, true));

        IElement link = cut.Find("a.chip");
        Assert.Equal("notas?categoria=MDFE", link.GetAttribute("href"));
        Assert.Equal("true", link.GetAttribute("aria-current"));
    }

    [Fact]
    public void Chip_WithOnClick_RendersToggleButton()
    {
        int clicks = 0;
        IRenderedComponent<Chip> cut = Render<Chip>(parameters => parameters
            .Add(p => p.Text, "CT-e")
            .Add(p => p.Selected, false)
            .Add(p => p.OnClick, () => clicks++));

        IElement button = cut.Find("button.chip");
        Assert.Equal("false", button.GetAttribute("aria-pressed"));
        Assert.Equal("button", button.GetAttribute("type"));

        button.Click();
        Assert.Equal(1, clicks);
    }
}
