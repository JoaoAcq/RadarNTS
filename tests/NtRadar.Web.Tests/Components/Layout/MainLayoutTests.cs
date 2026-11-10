using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Layout;

// Área do usuário no layout: "Entrar" para anônimos; e-mail e botão "Sair" para quem está logado
public class MainLayoutTests(AuthWebApplicationFactory factory) : IClassFixture<AuthWebApplicationFactory>
{
    [Fact]
    public async Task Anonymous_ShowsSignInLink()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        // As páginas exigem login; a 404 é pública e usa o layout completo
        string html = await (await client.GetAsync("/not-found")).Content.ReadAsStringAsync();

        Assert.Contains("href=\"Account/Login\"", html);
        Assert.DoesNotContain("Sair", html);
    }

    [Fact]
    public async Task Authenticated_ShowsEmailAndSignOutButton()
    {
        (HttpClient client, string email) = await AccountFlow.CreateSignedInClientAsync(factory);

        string html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));

        Assert.Contains(email, html);
        Assert.Contains("Sair", html);
        Assert.DoesNotContain("href=\"Account/Login\"", html);
    }

    // T-608: páginas de conta usam casca mínima (marca + tema), sem menus de navegação nem status da coleta
    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Account/Register")]
    [InlineData("/Account/AccessDenied")]
    public async Task AccountPages_UseMinimalAuthLayout(string path)
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        string html = await client.GetStringAsync(path);

        Assert.Contains("auth-shell", html);
        Assert.Contains("Radar", html);
        Assert.DoesNotContain("side-nav", html);
        Assert.DoesNotContain("bottom-nav", html);
        Assert.DoesNotContain("collection-status", html);
    }

    [Fact]
    public async Task RegularPages_KeepFullShell()
    {
        (HttpClient client, _) = await AccountFlow.CreateSignedInClientAsync(factory);

        string html = await client.GetStringAsync("/");

        Assert.Contains("side-nav", html);
        Assert.Contains("collection-status", html);
    }
}
