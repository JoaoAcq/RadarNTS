using AngleSharp.Dom;
using Bunit;
using NtRadar.Web.Components.Ui;

namespace NtRadar.Web.Tests.Components.Ui;

public class ButtonTests : BunitContext
{
    [Fact]
    public void Default_IsPrimaryMdButtonTypeButton()
    {
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters.AddChildContent("Salvar"));

        IElement button = cut.Find("button");
        Assert.Equal("button", button.GetAttribute("type"));
        Assert.Equal("Salvar", button.TextContent.Trim());
        Assert.True(button.ClassList.Contains("btn"));
        Assert.True(button.ClassList.Contains("btn--primary"));
        Assert.True(button.ClassList.Contains("btn--md"));
        Assert.False(button.HasAttribute("disabled"));
    }

    [Theory]
    [InlineData(ButtonVariant.Primary, "btn--primary")]
    [InlineData(ButtonVariant.Secondary, "btn--secondary")]
    [InlineData(ButtonVariant.Ghost, "btn--ghost")]
    [InlineData(ButtonVariant.Danger, "btn--danger")]
    public void Variant_SetsClass(ButtonVariant variant, string expectedClass)
    {
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .Add(p => p.Variant, variant)
            .AddChildContent("Ação"));

        Assert.True(cut.Find("button").ClassList.Contains(expectedClass));
    }

    [Fact]
    public void SizeAndBlock_SetClasses()
    {
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .Add(p => p.Size, ButtonSize.Lg)
            .Add(p => p.Block, true)
            .AddChildContent("Ação"));

        IElement button = cut.Find("button");
        Assert.True(button.ClassList.Contains("btn--lg"));
        Assert.True(button.ClassList.Contains("btn--block"));
    }

    [Fact]
    public void Submit_SetsType()
    {
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .Add(p => p.Type, "submit")
            .AddChildContent("Entrar"));

        Assert.Equal("submit", cut.Find("button").GetAttribute("type"));
    }

    [Fact]
    public void Click_InvokesCallback()
    {
        int clicks = 0;
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .Add(p => p.OnClick, () => clicks++)
            .AddChildContent("Ação"));

        cut.Find("button").Click();

        Assert.Equal(1, clicks);
    }

    [Fact]
    public void Disabled_SetsAttributeAndIgnoresClick()
    {
        int clicks = 0;
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .Add(p => p.Disabled, true)
            .Add(p => p.OnClick, () => clicks++)
            .AddChildContent("Ação"));

        IElement button = cut.Find("button");
        Assert.True(button.HasAttribute("disabled"));

        // O navegador já não dispara click em botão desabilitado; o componente também se protege
        cut.Find("button").Click();
        Assert.Equal(0, clicks);
    }

    [Fact]
    public void Loading_DisablesShowsSpinnerAndAriaBusy()
    {
        int clicks = 0;
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .Add(p => p.Loading, true)
            .Add(p => p.OnClick, () => clicks++)
            .AddChildContent("Salvar"));

        IElement button = cut.Find("button");
        Assert.True(button.HasAttribute("disabled"));
        Assert.Equal("true", button.GetAttribute("aria-busy"));
        Assert.True(button.ClassList.Contains("is-loading"));
        Assert.NotNull(cut.Find("svg.btn__spinner"));
        Assert.Contains("Salvar", button.TextContent);

        cut.Find("button").Click();
        Assert.Equal(0, clicks);
    }

    [Fact]
    public void Icon_RendersLeadingIcon()
    {
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .Add(p => p.Icon, "search")
            .AddChildContent("Buscar"));

        Assert.Single(cut.FindAll("button > svg.icon"));
    }

    [Fact]
    public void Href_RendersLink()
    {
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .Add(p => p.Href, "notas")
            .Add(p => p.Variant, ButtonVariant.Secondary)
            .AddChildContent("Ver notas"));

        IElement link = cut.Find("a");
        Assert.Equal("notas", link.GetAttribute("href"));
        Assert.True(link.ClassList.Contains("btn--secondary"));
        Assert.Empty(cut.FindAll("button"));
        Assert.Null(link.GetAttribute("role"));
    }

    [Fact]
    public void DisabledLink_HasNoHrefAndAriaDisabled()
    {
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .Add(p => p.Href, "notas")
            .Add(p => p.Disabled, true)
            .AddChildContent("Ver notas"));

        IElement link = cut.Find("a");
        Assert.False(link.HasAttribute("href"));
        Assert.Equal("true", link.GetAttribute("aria-disabled"));
        Assert.Equal("link", link.GetAttribute("role"));
    }

    [Fact]
    public void AdditionalAttributes_ArePassedThrough()
    {
        IRenderedComponent<Button> cut = Render<Button>(parameters => parameters
            .AddUnmatched("aria-label", "Fechar")
            .AddUnmatched("class", "extra")
            .AddChildContent("x"));

        IElement button = cut.Find("button");
        Assert.Equal("Fechar", button.GetAttribute("aria-label"));
        Assert.True(button.ClassList.Contains("extra"));
        Assert.True(button.ClassList.Contains("btn"));
    }
}
