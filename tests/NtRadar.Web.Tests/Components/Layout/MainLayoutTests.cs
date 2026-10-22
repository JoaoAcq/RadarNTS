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

        string html = await client.GetStringAsync("/");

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
}
