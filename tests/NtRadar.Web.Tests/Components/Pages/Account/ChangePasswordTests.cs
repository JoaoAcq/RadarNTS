using System.Net;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Pages.Account;

// Página /Account/ChangePassword: exige login, confere a senha atual (mensagens em português) e mantém o usuário logado
public class ChangePasswordTests(AuthWebApplicationFactory factory) : IClassFixture<AuthWebApplicationFactory>
{
    private const string NewPassword = "NovaSenha2026";

    private static Task<HttpResponseMessage> ChangeAsync(HttpClient client, string current, string next, string? confirm = null) =>
        AccountFlow.SubmitBlazorFormAsync(
            client,
            "/Account/ChangePassword",
            "change-password",
            new Dictionary<string, string>
            {
                ["Input.CurrentPassword"] = current,
                ["Input.NewPassword"] = next,
                ["Input.ConfirmPassword"] = confirm ?? next,
            });

    [Fact]
    public async Task Anonymous_RedirectsToLogin()
    {
        HttpClient client = AccountFlow.CreateClient(factory);

        HttpResponseMessage response = await client.GetAsync("/Account/ChangePassword");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login?ReturnUrl=", AccountFlow.RedirectPath(response));
    }

    [Fact]
    public async Task Get_RendersFormWithAntiforgeryToken()
    {
        (HttpClient client, string _) = await AccountFlow.CreateSignedInClientAsync(factory);

        HttpResponseMessage response = await client.GetAsync("/Account/ChangePassword");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"Input.CurrentPassword\"", html);
        Assert.Contains("name=\"Input.NewPassword\"", html);
        Assert.Contains("name=\"Input.ConfirmPassword\"", html);
        Assert.Contains("__RequestVerificationToken", html);
    }

    [Fact]
    public async Task Post_WrongCurrentPassword_ShowsPortugueseErrorAndKeepsOldPassword()
    {
        (HttpClient client, string email) = await AccountFlow.CreateSignedInClientAsync(factory);

        HttpResponseMessage response = await ChangeAsync(client, "SenhaErrada123", NewPassword);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Senha incorreta.", html);
        Assert.DoesNotContain("Senha alterada com sucesso.", html);

        // A senha antiga continua valendo
        using HttpClient other = AccountFlow.CreateClient(factory);
        Assert.True(AccountFlow.SetsAuthCookie(await AccountFlow.LoginAsync(other, email, AccountFlow.ValidPassword)));
    }

    [Fact]
    public async Task Post_WeakNewPassword_ShowsPortugueseRuleError()
    {
        (HttpClient client, string _) = await AccountFlow.CreateSignedInClientAsync(factory);

        HttpResponseMessage response = await ChangeAsync(client, AccountFlow.ValidPassword, "senhafraca1");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Contains("maiúscula", html);
        Assert.DoesNotContain("Senha alterada com sucesso.", html);
    }

    [Fact]
    public async Task Post_ConfirmationMismatch_ShowsValidationMessage()
    {
        (HttpClient client, string _) = await AccountFlow.CreateSignedInClientAsync(factory);

        HttpResponseMessage response = await ChangeAsync(client, AccountFlow.ValidPassword, NewPassword, "OutraSenha2026");
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Contains("A confirmação não confere com a nova senha.", html);
        Assert.DoesNotContain("Senha alterada com sucesso.", html);
    }

    [Fact]
    public async Task Post_Success_UpdatesPasswordAndKeepsTheUserSignedIn()
    {
        (HttpClient client, string email) = await AccountFlow.CreateSignedInClientAsync(factory);

        HttpResponseMessage response = await ChangeAsync(client, AccountFlow.ValidPassword, NewPassword);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Senha alterada com sucesso.", html);

        // O cookie foi renovado (RefreshSignInAsync) e a sessão continua valendo no security stamp novo
        Assert.True(AccountFlow.SetsAuthCookie(response));
        HttpResponseMessage profile = await client.GetAsync("/perfil");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        // A senha nova entra; a antiga não
        using HttpClient fresh = AccountFlow.CreateClient(factory);
        Assert.True(AccountFlow.SetsAuthCookie(await AccountFlow.LoginAsync(fresh, email, NewPassword)));
        using HttpClient stale = AccountFlow.CreateClient(factory);
        Assert.False(AccountFlow.SetsAuthCookie(await AccountFlow.LoginAsync(stale, email, AccountFlow.ValidPassword)));
    }
}
