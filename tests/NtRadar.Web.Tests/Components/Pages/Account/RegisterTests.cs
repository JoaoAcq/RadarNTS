using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages.Account;

// Página /Account/Register: cria a conta com UserManager, mostra erros do Identity em português e já autentica
public class RegisterTests(AuthWebApplicationFactory factory) : IClassFixture<AuthWebApplicationFactory>
{
    [Fact]
    public async Task Get_RendersRegisterForm()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.GetAsync("/Account/Register");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"Input.Email\"", html);
        Assert.Contains("name=\"Input.Password\"", html);
        Assert.Contains("name=\"Input.ConfirmPassword\"", html);
        Assert.Contains("__RequestVerificationToken", html);
    }

    [Fact]
    public async Task Get_RendersLiveValidationHooksAndPasswordRules()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        string html = WebUtility.HtmlDecode(await client.GetStringAsync("/Account/Register"));

        // Ganchos do NtRadar.Web.lib.module.js: e-mail ao sair do campo, requisitos ao digitar, confirmação ao digitar
        Assert.Contains("data-validate-email", html);
        Assert.Contains("data-password-rules=\"register-password-rules\"", html);
        Assert.Contains("data-confirm-for=\"register-password\"", html);
        Assert.Contains("id=\"register-password-rules\"", html);
        foreach (string rule in new[] { "length", "upper", "lower", "digit" })
        {
            Assert.Contains($"data-rule=\"{rule}\"", html);
        }
        Assert.Contains("Pelo menos 8 caracteres", html);
        Assert.DoesNotContain("100 caracteres", html);
    }

    [Fact]
    public async Task Post_ShortPassword_ShowsMinimumOnlyWithoutMaximum()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await AccountFlow.RegisterAsync(client, AccountFlow.NewEmail(), "Ab1", confirmPassword: "Ab1");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("A senha precisa ter pelo menos 8 caracteres.", html);
        Assert.DoesNotContain("entre 8 e 100", html);
        Assert.False(AccountFlow.SetsAuthCookie(response));
    }

    [Fact]
    public async Task Post_ValidData_CreatesAccountSignsInAndRedirectsHome()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await AccountFlow.RegisterAsync(client, AccountFlow.NewEmail(), AccountFlow.ValidPassword);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", AccountFlow.RedirectPath(response));
        Assert.True(AccountFlow.SetsAuthCookie(response));
    }

    [Fact]
    public async Task Post_PasswordConfirmationMismatch_ShowsErrorWithoutAccount()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await AccountFlow.RegisterAsync(
            client, AccountFlow.NewEmail(), AccountFlow.ValidPassword, confirmPassword: "OutraSenha2026");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("A confirmação não confere com a senha.", html);
        Assert.False(AccountFlow.SetsAuthCookie(response));
    }

    [Fact]
    public async Task Post_WeakPassword_ShowsIdentityErrorsInPortuguese()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await AccountFlow.RegisterAsync(client, AccountFlow.NewEmail(), "senhafraca");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("A senha precisa ter pelo menos um dígito (0-9).", html);
        Assert.Contains("A senha precisa ter pelo menos uma letra maiúscula (A-Z).", html);
        Assert.False(AccountFlow.SetsAuthCookie(response));
    }

    [Fact]
    public async Task Post_DuplicateEmail_ShowsSinglePortugueseError()
    {
        string email = AccountFlow.NewEmail();
        using (HttpClient first = AccountFlow.CreateClient(factory))
        {
            await AccountFlow.RegisterAsync(first, email, AccountFlow.ValidPassword);
        }

        HttpClient client = AccountFlow.CreateClient(factory);
        HttpResponseMessage response = await AccountFlow.RegisterAsync(client, email, AccountFlow.ValidPassword);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // E-mail e nome de usuário são o mesmo valor: a mensagem aparece uma vez só
        const string message = "Já existe uma conta com este e-mail.";
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, System.Text.RegularExpressions.Regex.Escape(message)));
        Assert.False(AccountFlow.SetsAuthCookie(response));
    }
}
