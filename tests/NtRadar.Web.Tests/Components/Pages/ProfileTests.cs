using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NtRadar.Web.Presentation;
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
    public async Task Authenticated_ShowsAccountCategoriesAndAppearanceSections()
    {
        FakePreferencesActions preferences = new();
        (HttpClient client, string email) = await AccountFlow.CreateSignedInClientAsync(WithPreferences(preferences));

        string html = await client.GetStringAsync("/perfil");
        IDocument page = new HtmlParser().ParseDocument(html);
        string[] headings = [.. page.QuerySelectorAll(".profile h2").Select(heading => heading.TextContent.Trim())];

        Assert.Equal(["Dados da conta", "Categorias acompanhadas", "Aparência"], headings);
        Assert.Contains(email, WebUtility.HtmlDecode(html));

        // Conta: troca de senha e Sair (POST com antiforgery)
        Assert.Contains(page.QuerySelectorAll(".profile a"), link => link.GetAttribute("href") == "Account/ChangePassword");
        IElement logout = page.QuerySelectorAll(".profile form")
            .First(form => form.GetAttribute("action") == "Account/Logout");
        Assert.NotNull(logout.QuerySelector("input[name='__RequestVerificationToken']"));

        // Categorias: um interruptor por categoria, com a contagem de NTs
        Assert.Equal(4, page.QuerySelectorAll("input.prefs__switch").Length);
        Assert.Contains("12 NTs", html);

        // Aparência: Claro / Escuro / Automático
        IElement theme = page.QuerySelector(".profile form.theme-toggle")!;
        Assert.Equal(
            ["Claro", "Escuro", "Automático"],
            theme.QuerySelectorAll(".theme-toggle__option").Select(option => option.TextContent.Trim()));
    }

    [Fact]
    public async Task Authenticated_WhenCategoriesCannotBeLoaded_ShowsWarningInsteadOfFailing()
    {
        FakePreferencesActions preferences = new() { ListFailure = new InvalidOperationException("banco fora do ar") };
        (HttpClient client, string _) = await AccountFlow.CreateSignedInClientAsync(WithPreferences(preferences));

        HttpResponseMessage response = await client.GetAsync("/perfil");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Não foi possível carregar as categorias", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("banco fora do ar", html);
    }

    private WebApplicationFactory<Program> WithPreferences(FakePreferencesActions preferences) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPreferencesActions>();
            services.AddSingleton<IPreferencesActions>(preferences);
        }));

    [Theory]
    [InlineData("/")]
    [InlineData("/notas")]
    [InlineData("/cronograma")]
    public async Task Pages_RequireLogin(string path)
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login?ReturnUrl=", AccountFlow.RedirectPath(response));
    }

    [Fact]
    public async Task Health_IsAnonymous()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
