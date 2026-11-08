using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using NtRadar.Web.Components.Ui;

namespace NtRadar.Web.Tests.Components.Ui;

// SectionErrorBoundary: exceção de renderização numa seção vira aviso amigável, com "Tentar novamente"
public class SectionErrorBoundaryTests : BunitContext
{
    // Falha só enquanto Fail for true, para testar o Recover
    private sealed class Flaky : ComponentBase
    {
        public static bool Fail { get; set; }

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
        {
            if (Fail)
            {
                throw new InvalidOperationException("detalhe interno secreto");
            }

            builder.AddMarkupContent(0, "<p class=\"ok\">Tudo certo</p>");
        }
    }

    public SectionErrorBoundaryTests() => SetRendererInfo(new RendererInfo("Static", isInteractive: false));

    private IRenderedComponent<SectionErrorBoundary> RenderBoundary() =>
        Render<SectionErrorBoundary>(parameters => parameters
            .AddChildContent<Flaky>());

    [Fact]
    public void WithoutError_RendersChildContent()
    {
        Flaky.Fail = false;

        IRenderedComponent<SectionErrorBoundary> cut = RenderBoundary();

        Assert.Equal("Tudo certo", cut.Find(".ok").TextContent);
        Assert.Empty(cut.FindAll(".section-error"));
    }

    [Fact]
    public void ChildThrows_ShowsFriendlyMessageWithoutExceptionDetails()
    {
        Flaky.Fail = true;

        IRenderedComponent<SectionErrorBoundary> cut = RenderBoundary();

        Assert.Equal("alert", cut.Find(".section-error").GetAttribute("role"));
        Assert.Contains("Não foi possível mostrar esta seção.", cut.Markup);
        Assert.Contains("Tentar novamente", cut.Find(".section-error__retry").TextContent);
        Assert.DoesNotContain("detalhe interno secreto", cut.Markup);
        Assert.DoesNotContain("InvalidOperationException", cut.Markup);
    }

    [Fact]
    public void Interactive_RetryRecoversWhenTheChildWorksAgain()
    {
        SetRendererInfo(new RendererInfo("Server", isInteractive: true));
        Flaky.Fail = true;
        IRenderedComponent<SectionErrorBoundary> cut = RenderBoundary();

        Flaky.Fail = false;
        cut.Find("button.section-error__retry").Click();

        Assert.Equal("Tudo certo", cut.Find(".ok").TextContent);
        Assert.Empty(cut.FindAll(".section-error"));
    }

    [Fact]
    public void Static_RetryIsALinkThatReloadsThePage()
    {
        SetRendererInfo(new RendererInfo("Static", isInteractive: false));
        Flaky.Fail = true;

        IRenderedComponent<SectionErrorBoundary> cut = RenderBoundary();

        Assert.NotNull(cut.Find("a.section-error__retry").GetAttribute("href"));
        Assert.Empty(cut.FindAll("button.section-error__retry"));
    }

    [Fact]
    public void CustomTitle_IsShown()
    {
        Flaky.Fail = true;

        IRenderedComponent<SectionErrorBoundary> cut = Render<SectionErrorBoundary>(parameters => parameters
            .Add(p => p.Title, "Falha nos marcos")
            .AddChildContent<Flaky>());

        Assert.Contains("Falha nos marcos", cut.Find(".section-error__title").TextContent);
    }
}
