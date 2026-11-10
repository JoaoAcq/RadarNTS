using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Infrastructure.Identity;
using NtRadar.Web.Authentication;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Authentication;

// Login com Google e GitHub (F-001): provedores só com chaves, botões no Entrar, ida ao provedor e decisão na volta
public class ExternalLoginTests(AuthWebApplicationFactory factory) : IClassFixture<AuthWebApplicationFactory>
{
    private WebApplicationFactory<Program> WithProviders() =>
        factory.WithWebHostBuilder(builder => builder
            .UseSetting("Authentication:Google:ClientId", "google-id-teste")
            .UseSetting("Authentication:Google:ClientSecret", "google-segredo-teste")
            .UseSetting("Authentication:GitHub:ClientId", "github-id-teste")
            .UseSetting("Authentication:GitHub:ClientSecret", "github-segredo-teste"));

    [Fact]
    public async Task LoginPage_WithoutKeys_HasNoExternalButtons()
    {
        string html = await AccountFlow.CreateClient(factory).GetStringAsync("/Account/Login");

        Assert.DoesNotContain("ou entre com", html);
    }

    [Fact]
    public async Task LoginPage_WithKeys_ShowsGoogleAndGitHub()
    {
        string html = await AccountFlow.CreateClient(WithProviders()).GetStringAsync("/Account/Login");

        Assert.Contains("ou entre com", html);
        Assert.Contains("value=\"Google\"", html);
        Assert.Contains("value=\"GitHub\"", html);
    }

    [Theory]
    [InlineData("Google", "accounts.google.com")]
    [InlineData("GitHub", "github.com")]
    public async Task Post_KnownProvider_RedirectsToTheProvider(string provider, string host)
    {
        HttpClient client = AccountFlow.CreateClient(WithProviders());
        Dictionary<string, string> fields = AccountFlow.ReadHiddenFields(
            await client.GetStringAsync("/Account/Login"),
            form => form.QuerySelector($"input[name=provider][value={provider}]") is not null);

        HttpResponseMessage response = await client.PostAsync(ExternalLoginEndpoints.LoginPath, new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(host, response.Headers.Location!.Host);
    }

    [Fact]
    public async Task Post_UnknownProvider_IsRejected()
    {
        HttpClient client = AccountFlow.CreateClient(WithProviders());
        Dictionary<string, string> fields = AccountFlow.ReadHiddenFields(
            await client.GetStringAsync("/Account/Login"),
            form => form.QuerySelector("input[name=provider][value=Google]") is not null);
        fields["provider"] = "Inexistente";

        HttpResponseMessage response = await client.PostAsync(ExternalLoginEndpoints.LoginPath, new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Callback_WithoutProviderCookie_ReturnsToLoginWithError()
    {
        HttpResponseMessage response = await AccountFlow.CreateClient(factory).GetAsync(ExternalLoginEndpoints.CallbackPath);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/Account/Login?erro={ExternalLoginErrors.Failed}", AccountFlow.RedirectPath(response));
    }

    [Fact]
    public async Task LoginPage_ShowsTheMessageOfAKnownErrorCode()
    {
        string html = WebUtility.HtmlDecode(
            await AccountFlow.CreateClient(factory).GetStringAsync($"/Account/Login?erro={ExternalLoginErrors.EmailInUse}"));

        Assert.Contains("Já existe uma conta com este e-mail", html);
    }

    [Fact]
    public async Task SignIn_NewVerifiedEmail_CreatesTheAccountLinkedToTheProvider()
    {
        string email = AccountFlow.NewEmail();

        (ExternalLoginOutcome outcome, ApplicationUser? user, IList<UserLoginInfo> logins) = await RunSignInAsync(Info("g-1", email));

        Assert.Equal(ExternalLoginOutcome.Created, outcome);
        Assert.NotNull(user);
        Assert.True(user.EmailConfirmed);
        Assert.Contains(logins, login => login.LoginProvider == ExternalLoginProviders.Google && login.ProviderKey == "g-1");
    }

    [Fact]
    public async Task SignIn_AlreadyLinked_SignsIn()
    {
        string email = AccountFlow.NewEmail();
        await RunSignInAsync(Info("g-2", email));

        (ExternalLoginOutcome outcome, _, _) = await RunSignInAsync(Info("g-2", email));

        Assert.Equal(ExternalLoginOutcome.SignedIn, outcome);
    }

    [Fact]
    public async Task SignIn_EmailOfAnExistingAccount_IsRefusedWithoutLinking()
    {
        string email = AccountFlow.NewEmail();
        await AccountFlow.RegisterAsync(AccountFlow.CreateClient(factory), email, AccountFlow.ValidPassword);

        (ExternalLoginOutcome outcome, ApplicationUser? user, IList<UserLoginInfo> logins) = await RunSignInAsync(Info("g-3", email));

        Assert.Equal(ExternalLoginOutcome.EmailInUse, outcome);
        Assert.NotNull(user);
        Assert.Empty(logins);
    }

    [Fact]
    public async Task SignIn_WithoutVerifiedEmail_IsRefused()
    {
        (ExternalLoginOutcome outcome, _, _) = await RunSignInAsync(Info("g-4", email: null));

        Assert.Equal(ExternalLoginOutcome.MissingEmail, outcome);
    }

    [Fact]
    public void ReadGoogleUser_UnverifiedEmail_IsDropped()
    {
        using JsonDocument verified = JsonDocument.Parse("""{"sub":"1","email":"a@exemplo.com","email_verified":true,"name":"A"}""");
        using JsonDocument unverified = JsonDocument.Parse("""{"sub":"2","email":"b@exemplo.com","email_verified":false}""");

        Assert.Equal(new ExternalUser("1", "a@exemplo.com", "A"), ExternalLoginProviders.ReadGoogleUser(verified.RootElement));
        Assert.Null(ExternalLoginProviders.ReadGoogleUser(unverified.RootElement).Email);
    }

    [Fact]
    public void ReadGitHubPrimaryEmail_OnlyPrimaryAndVerified()
    {
        using JsonDocument emails = JsonDocument.Parse("""
            [{"email":"publico@exemplo.com","primary":false,"verified":true},
             {"email":"principal@exemplo.com","primary":true,"verified":true}]
            """);
        using JsonDocument unverified = JsonDocument.Parse("""[{"email":"x@exemplo.com","primary":true,"verified":false}]""");

        Assert.Equal("principal@exemplo.com", ExternalLoginProviders.ReadGitHubPrimaryEmail(emails.RootElement));
        Assert.Null(ExternalLoginProviders.ReadGitHubPrimaryEmail(unverified.RootElement));
    }

    private static ExternalLoginInfo Info(string key, string? email)
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, key)];
        if (email is not null)
        {
            claims.Add(new Claim(ClaimTypes.Email, email));
        }

        ClaimsPrincipal principal = new(new ClaimsIdentity(claims, ExternalLoginProviders.Google));
        return new ExternalLoginInfo(principal, ExternalLoginProviders.Google, key, ExternalLoginProviders.Google);
    }

    private async Task<(ExternalLoginOutcome Outcome, ApplicationUser? User, IList<UserLoginInfo> Logins)> RunSignInAsync(ExternalLoginInfo info)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IServiceProvider services = scope.ServiceProvider;
        services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { RequestServices = services };

        UserManager<ApplicationUser> users = services.GetRequiredService<UserManager<ApplicationUser>>();
        ExternalLoginOutcome outcome = await ExternalLoginEndpoints.SignInAsync(
            services.GetRequiredService<SignInManager<ApplicationUser>>(), users, info);

        string email = info.Principal.FindFirstValue(ClaimTypes.Email) ?? "";
        ApplicationUser? user = email.Length > 0 ? await users.FindByEmailAsync(email) : null;
        IList<UserLoginInfo> logins = user is null ? [] : await users.GetLoginsAsync(user);
        return (outcome, user, logins);
    }
}
