using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages.Account;

// Página /Account/Login: formulário SSR, PasswordSignInAsync com bloqueio e returnUrl só local
public class LoginTests(AuthWebApplicationFactory factory) : IClassFixture<AuthWebApplicationFactory>
{
    [Fact]
    public async Task Get_RendersLoginForm()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.GetAsync("/Account/Login");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"Input.Email\"", html);
        Assert.Contains("name=\"Input.Password\"", html);
        Assert.Contains("__RequestVerificationToken", html);
    }

    [Fact]
    public async Task Post_ValidCredentials_SetsAuthCookieAndRedirectsHome()
    {
        string email = AccountFlow.NewEmail();
        using (HttpClient registerClient = AccountFlow.CreateClient(factory))
        {
            await AccountFlow.RegisterAsync(registerClient, email, AccountFlow.ValidPassword);
        }

        HttpClient client = AccountFlow.CreateClient(factory);
        HttpResponseMessage response = await AccountFlow.LoginAsync(client, email, AccountFlow.ValidPassword);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", AccountFlow.RedirectPath(response));
        Assert.True(AccountFlow.SetsAuthCookie(response));
    }

    [Fact]
    public async Task Post_WrongPassword_ShowsErrorWithoutAuthCookie()
    {
        string email = AccountFlow.NewEmail();
        using (HttpClient registerClient = AccountFlow.CreateClient(factory))
        {
            await AccountFlow.RegisterAsync(registerClient, email, AccountFlow.ValidPassword);
        }

        HttpClient client = AccountFlow.CreateClient(factory);
        HttpResponseMessage response = await AccountFlow.LoginAsync(client, email, "SenhaErrada123");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("E-mail ou senha inválidos.", WebUtility.HtmlDecode(html));
        Assert.False(AccountFlow.SetsAuthCookie(response));
    }

    [Fact]
    public async Task Post_UnknownEmail_ShowsSameGenericError()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await AccountFlow.LoginAsync(client, AccountFlow.NewEmail(), AccountFlow.ValidPassword);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("E-mail ou senha inválidos.", html);
        Assert.False(AccountFlow.SetsAuthCookie(response));
    }

    [Fact]
    public async Task Post_RepeatedWrongPasswords_LocksAccount()
    {
        string email = AccountFlow.NewEmail();
        using (HttpClient registerClient = AccountFlow.CreateClient(factory))
        {
            await AccountFlow.RegisterAsync(registerClient, email, AccountFlow.ValidPassword);
        }

        HttpClient client = AccountFlow.CreateClient(factory);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            await AccountFlow.LoginAsync(client, email, "SenhaErrada123");
        }

        // Mesmo com a senha certa, a conta fica bloqueada depois de 5 falhas (lockoutOnFailure)
        HttpResponseMessage response = await AccountFlow.LoginAsync(client, email, AccountFlow.ValidPassword);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Contains("Conta bloqueada temporariamente", html);
        Assert.False(AccountFlow.SetsAuthCookie(response));
    }

    [Theory]
    [InlineData("https://malicioso.example/roubo")]
    [InlineData("//malicioso.example/roubo")]
    [InlineData("/\\malicioso.example/roubo")]
    [InlineData("javascript:alert(1)")]
    public async Task Post_ExternalReturnUrl_IsIgnored(string returnUrl)
    {
        (HttpClient _, string email) = await AccountFlow.CreateSignedInClientAsync(factory);
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await AccountFlow.LoginAsync(client, email, AccountFlow.ValidPassword, returnUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", AccountFlow.RedirectPath(response));
    }

    [Fact]
    public async Task Post_LocalReturnUrl_RedirectsThere()
    {
        (HttpClient _, string email) = await AccountFlow.CreateSignedInClientAsync(factory);
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await AccountFlow.LoginAsync(client, email, AccountFlow.ValidPassword, "/perfil");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/perfil", AccountFlow.RedirectPath(response));
    }
}
