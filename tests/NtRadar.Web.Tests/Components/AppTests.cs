using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components;

// Documento raiz: idioma pt-BR, tema pelo sistema e folhas de estilo do design system
public class AppTests(RadarWebApplicationFactory factory) : IClassFixture<RadarWebApplicationFactory>
{
    [Fact]
    public async Task Html_IsPortugueseAndSupportsBothColorSchemes()
    {
        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync("/");

        Assert.Contains("<html lang=\"pt-BR\"", html);
        Assert.Contains("name=\"color-scheme\" content=\"light dark\"", html);
    }

    [Fact]
    public async Task AppCss_HasNoBootstrapLeftoversAndDefinesThemes()
    {
        HttpClient client = factory.CreateClient();

        string css = await client.GetStringAsync("/app.css");

        Assert.DoesNotContain("--bs-", css);
        Assert.DoesNotContain("form-floating", css);
        Assert.Contains("--color-primary", css);
        Assert.Contains("[data-theme=\"dark\"]", css);
        Assert.Contains("prefers-color-scheme: dark", css);
        Assert.Contains("prefers-reduced-motion: reduce", css);
        Assert.Contains("font-display: swap", css);
        Assert.Contains("--color-milestone-mandatory-soft", css);
        Assert.Contains("--color-nav-active-bg", css);
    }
}
