using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages;

// /perfil é a única rota protegida por enquanto; "/" e "/health" continuam públicos
public class ProfileTests(AuthWebApplicationFactory factory) : IClassFixture<AuthWebApplicationFactory>
{
    [Fact]
    public async Task Anonymous_RedirectsToLoginWithReturnUrl()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.GetAsync("/perfil");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/Login?ReturnUrl=%2Fperfil", AccountFlow.RedirectPath(response));
    }

    [Fact]
    public async Task Authenticated_ShowsProfile()
    {
        (HttpClient client, string email) = await AccountFlow.CreateSignedInClientAsync(factory);

        HttpResponseMessage response = await client.GetAsync("/perfil");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(email, html);
    }

    [Fact]
    public async Task Home_IsPublic()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_IsAnonymous()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
