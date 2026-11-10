using System.Net;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Hosting;

// Tema escuro/claro/sistema: o cookie "radar-theme" vira data-theme no <html> já no SSR (sem piscar),
// e o POST /Preferences/Theme (com antiforgery) grava ou apaga o cookie e volta para a página
public class ThemeEndpointsTests(SignedInWebApplicationFactory factory) : IClassFixture<SignedInWebApplicationFactory>
{
    private const string CookieName = "radar-theme";

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public async Task ThemeCookie_SetsDataThemeOnHtml(string theme)
    {
        IHtmlDocument document = await GetWithCookieAsync("/", $"{CookieName}={theme}");

        Assert.Equal(theme, document.DocumentElement.GetAttribute("data-theme"));
        Assert.Equal("pt-BR", document.DocumentElement.GetAttribute("lang"));
    }

    [Fact]
    public async Task ExplicitTheme_RendersSingleThemeColor()
    {
        IHtmlDocument document = await GetWithCookieAsync("/", $"{CookieName}=dark");

        var themeColor = Assert.Single(document.QuerySelectorAll("meta[name='theme-color']"));
        Assert.Equal("#0E0E10", themeColor.GetAttribute("content"));
    }

    [Theory]
    [InlineData("roxo")]
    [InlineData("system")]
    [InlineData("DARK")]
    public async Task InvalidOrSystemCookie_IsIgnored(string value)
    {
        IHtmlDocument document = await GetWithCookieAsync("/", $"{CookieName}={value}");

        Assert.False(document.DocumentElement.HasAttribute("data-theme"));
        Assert.Equal(2, document.QuerySelectorAll("meta[name='theme-color']").Length);
    }

    [Fact]
    public async Task NoCookie_FollowsSystem()
    {
        IHtmlDocument document = await GetWithCookieAsync("/", null);

        Assert.False(document.DocumentElement.HasAttribute("data-theme"));
    }

    [Fact]
    public async Task Post_WithAntiforgery_SetsCookieAndRedirectsBack()
    {
        HttpClient client = AccountFlow.CreateClient(factory);
        Dictionary<string, string> fields = await ThemeFormFieldsAsync(client, "/cronograma");
        fields["Theme"] = "dark";

        HttpResponseMessage response = await client.PostAsync("/Preferences/Theme", new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/cronograma", AccountFlow.RedirectPath(response));
        string cookie = Assert.Single(SetCookies(response), value => value.StartsWith(CookieName + "=", StringComparison.Ordinal));
        Assert.StartsWith($"{CookieName}=dark;", cookie);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Post_ThenGet_RendersChosenTheme()
    {
        HttpClient client = factory.CreateClient();
        Dictionary<string, string> fields = await ThemeFormFieldsAsync(client, "/");
        fields["Theme"] = "light";

        await client.PostAsync("/Preferences/Theme", new FormUrlEncodedContent(fields));
        IHtmlDocument document = new HtmlParser().ParseDocument(await client.GetStringAsync("/"));

        Assert.Equal("light", document.DocumentElement.GetAttribute("data-theme"));
        Assert.Equal("true", document.QuerySelector("button[name='Theme'][value='light']")!.GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task Post_System_DeletesCookie()
    {
        HttpClient client = AccountFlow.CreateClient(factory);
        Dictionary<string, string> fields = await ThemeFormFieldsAsync(client, "/");
        fields["Theme"] = "system";

        HttpResponseMessage response = await client.PostAsync("/Preferences/Theme", new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(SetCookies(response), value => value.StartsWith(CookieName + "=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Post_WithoutAntiforgery_IsRejected()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.PostAsync("/Preferences/Theme", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["Theme"] = "dark", ["ReturnUrl"] = "/" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(SetCookies(response), value => value.StartsWith(CookieName + "=", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("roxo")]
    [InlineData("")]
    public async Task Post_InvalidTheme_IsRejected(string theme)
    {
        HttpClient client = AccountFlow.CreateClient(factory);
        Dictionary<string, string> fields = await ThemeFormFieldsAsync(client, "/");
        fields["Theme"] = theme;

        HttpResponseMessage response = await client.PostAsync("/Preferences/Theme", new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(SetCookies(response), value => value.StartsWith(CookieName + "=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Post_ExternalReturnUrl_RedirectsHome()
    {
        HttpClient client = AccountFlow.CreateClient(factory);
        Dictionary<string, string> fields = await ThemeFormFieldsAsync(client, "/");
        fields["Theme"] = "dark";
        fields["ReturnUrl"] = "https://malicioso.example/";

        HttpResponseMessage response = await client.PostAsync("/Preferences/Theme", new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", AccountFlow.RedirectPath(response));
    }

    [Fact]
    public async Task Get_IsNotAllowed()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.GetAsync("/Preferences/Theme?Theme=dark");

        Assert.DoesNotContain(SetCookies(response), value => value.StartsWith(CookieName + "=", StringComparison.Ordinal));
    }

    private async Task<IHtmlDocument> GetWithCookieAsync(string path, string? cookie)
    {
        // Sem o contêiner de cookies do cliente, para o cabeçalho Cookie ir exatamente como escrito
        HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        HttpResponseMessage response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }

    private static async Task<Dictionary<string, string>> ThemeFormFieldsAsync(HttpClient client, string path) =>
        AccountFlow.ReadHiddenFields(await client.GetStringAsync(path), form =>
            string.Equals(form.GetAttribute("action"), "Preferences/Theme", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? values) ? values : [];
}
