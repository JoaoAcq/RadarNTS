using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;

namespace NtRadar.Web.Tests.Support;

// Fluxos de conta usados pelos testes de integração: abre a página, lê os campos ocultos do formulário
// (token antiforgery e _handler do Blazor) e envia o POST como um navegador faria
internal static class AccountFlow
{
    public const string AuthCookieName = ".AspNetCore.Identity.Application";

    // Senha válida para as regras do Identity da aplicação (8+, dígito, minúscula e maiúscula)
    public const string ValidPassword = "Radar2026Senha";

    public static HttpClient CreateClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    public static string NewEmail() => $"usuario-{Guid.NewGuid():N}@exemplo.com";

    public static Task<HttpResponseMessage> RegisterAsync(
        HttpClient client, string email, string password, string? confirmPassword = null, string? returnUrl = null) =>
        SubmitBlazorFormAsync(
            client,
            WithReturnUrl("/Account/Register", returnUrl),
            "register",
            new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = password,
                ["Input.ConfirmPassword"] = confirmPassword ?? password,
            });

    public static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password, string? returnUrl = null) =>
        SubmitBlazorFormAsync(
            client,
            WithReturnUrl("/Account/Login", returnUrl),
            "login",
            new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = password,
            });

    // Cadastra um usuário num cliente descartável e devolve um cliente novo já autenticado pelo login
    public static async Task<(HttpClient Client, string Email)> CreateSignedInClientAsync(WebApplicationFactory<Program> factory)
    {
        string email = NewEmail();
        using (HttpClient registerClient = CreateClient(factory))
        {
            HttpResponseMessage register = await RegisterAsync(registerClient, email, ValidPassword);
            Assert.True(SetsAuthCookie(register), "o cadastro deveria autenticar o usuário");
        }

        HttpClient client = CreateClient(factory);
        HttpResponseMessage login = await LoginAsync(client, email, ValidPassword);
        Assert.True(SetsAuthCookie(login), "o login deveria gravar o cookie de autenticação");
        return (client, email);
    }

    public static async Task<HttpResponseMessage> SubmitBlazorFormAsync(
        HttpClient client, string url, string formName, IReadOnlyDictionary<string, string> values)
    {
        string html = await client.GetStringAsync(url);
        Dictionary<string, string> fields = ReadHiddenFields(html, form =>
            form.QuerySelector($"input[name='_handler'][value='{formName}']") is not null);

        foreach ((string name, string value) in values)
        {
            fields[name] = value;
        }

        return await client.PostAsync(url, new FormUrlEncodedContent(fields));
    }

    // Campos ocultos do primeiro formulário que satisfaz o filtro (falha o teste se não houver)
    public static Dictionary<string, string> ReadHiddenFields(string html, Func<IHtmlFormElement, bool> match)
    {
        IHtmlDocument document = new HtmlParser().ParseDocument(html);
        IHtmlFormElement? form = document.Forms.FirstOrDefault(match);
        Assert.NotNull(form);

        return form.QuerySelectorAll("input[type='hidden']")
            .OfType<IHtmlInputElement>()
            .Where(input => !string.IsNullOrEmpty(input.Name))
            .ToDictionary(input => input.Name!, input => input.Value);
    }

    // Cookie de autenticação gravado (com valor); a remoção no logout vem com valor vazio
    public static bool SetsAuthCookie(HttpResponseMessage response) =>
        SetCookies(response).Any(cookie => cookie.StartsWith(AuthCookieName + "=", StringComparison.Ordinal)
            && !cookie.StartsWith(AuthCookieName + "=;", StringComparison.Ordinal));

    public static bool ClearsAuthCookie(HttpResponseMessage response) =>
        SetCookies(response).Any(cookie => cookie.StartsWith(AuthCookieName + "=;", StringComparison.Ordinal));

    // Caminho (com query) para onde a resposta redireciona, resolvido contra o host de teste
    public static string RedirectPath(HttpResponseMessage response)
    {
        Uri location = response.Headers.Location ?? throw new InvalidOperationException("resposta sem Location");
        Uri absolute = location.IsAbsoluteUri ? location : new Uri(new Uri("http://localhost"), location);
        Assert.Equal("localhost", absolute.Host);
        return absolute.PathAndQuery;
    }

    private static IEnumerable<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? values) ? values : [];

    private static string WithReturnUrl(string path, string? returnUrl) =>
        returnUrl is null ? path : $"{path}?ReturnUrl={Uri.EscapeDataString(returnUrl)}";
}
