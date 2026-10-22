using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Authentication;

// POST /Account/Logout: só com token antiforgery (formulário "Sair" do layout); remove o cookie e volta para a home
public class AccountEndpointsTests(AuthWebApplicationFactory factory) : IClassFixture<AuthWebApplicationFactory>
{
    [Fact]
    public async Task Logout_WithAntiforgeryToken_ClearsAuthCookieAndRedirectsHome()
    {
        (HttpClient client, string _) = await AccountFlow.CreateSignedInClientAsync(factory);
        string home = await client.GetStringAsync("/");
        Dictionary<string, string> fields = AccountFlow.ReadHiddenFields(
            home, form => IsLogoutForm(form));

        HttpResponseMessage response = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", AccountFlow.RedirectPath(response));
        Assert.True(AccountFlow.ClearsAuthCookie(response));
    }

    [Fact]
    public async Task Logout_WithoutAntiforgeryToken_IsRejected()
    {
        (HttpClient client, string _) = await AccountFlow.CreateSignedInClientAsync(factory);

        HttpResponseMessage response = await client.PostAsync(
            "/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string> { ["ReturnUrl"] = "/" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(AccountFlow.ClearsAuthCookie(response));
    }

    [Fact]
    public async Task Logout_ExternalReturnUrl_RedirectsHome()
    {
        (HttpClient client, string _) = await AccountFlow.CreateSignedInClientAsync(factory);
        string home = await client.GetStringAsync("/");
        Dictionary<string, string> fields = AccountFlow.ReadHiddenFields(
            home, form => IsLogoutForm(form));
        fields["ReturnUrl"] = "https://malicioso.example/";

        HttpResponseMessage response = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", AccountFlow.RedirectPath(response));
    }

    // Formulário "Sair" do layout, identificado pelo atributo action (relativo à base "/")
    private static bool IsLogoutForm(AngleSharp.Html.Dom.IHtmlFormElement form) =>
        string.Equals(form.GetAttribute("action"), "Account/Logout", StringComparison.OrdinalIgnoreCase);
}
