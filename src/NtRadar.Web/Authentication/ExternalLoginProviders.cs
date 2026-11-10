using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Identity;

namespace NtRadar.Web.Authentication;

// Login com Google e GitHub (F-001, D-06) pelo handler OAuth genérico do ASP.NET Core (sem pacotes extras).
// Cada provedor só é registrado quando ClientId e ClientSecret estão configurados (user-secrets em dev, variáveis de
// ambiente no Docker): sem chaves, a tela de login mostra só e-mail e senha.
// O resultado vai para o cookie externo do Identity; ExternalLoginEndpoints decide entrar, criar a conta ou recusar.
// Só e-mails verificados pelo provedor viram claim de e-mail (o vínculo por e-mail depende disso).
public static class ExternalLoginProviders
{
    public const string Google = "Google";
    public const string GitHub = "GitHub";

    public static AuthenticationBuilder AddExternalLoginProviders(this AuthenticationBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        if (TryReadClient(configuration, Google, out string googleId, out string googleSecret))
        {
            builder.AddOAuth(Google, "Google", options =>
            {
                Configure(options, googleId, googleSecret, "/signin-google");
                options.AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
                options.TokenEndpoint = "https://oauth2.googleapis.com/token";
                options.UserInformationEndpoint = "https://openidconnect.googleapis.com/v1/userinfo";
                options.UsePkce = true;
                options.Scope.Add("openid");
                options.Scope.Add("email");
                options.Scope.Add("profile");
                options.Events.OnCreatingTicket = context => AddClaimsAsync(context, ReadGoogleUser);
            });
        }

        if (TryReadClient(configuration, GitHub, out string gitHubId, out string gitHubSecret))
        {
            builder.AddOAuth(GitHub, "GitHub", options =>
            {
                Configure(options, gitHubId, gitHubSecret, "/signin-github");
                options.AuthorizationEndpoint = "https://github.com/login/oauth/authorize";
                options.TokenEndpoint = "https://github.com/login/oauth/access_token";
                options.UserInformationEndpoint = "https://api.github.com/user";
                options.Scope.Add("read:user");
                options.Scope.Add("user:email");
                options.Events.OnCreatingTicket = AddGitHubClaimsAsync;
            });
        }

        return builder;
    }

    public static bool TryReadClient(IConfiguration configuration, string provider, out string clientId, out string clientSecret)
    {
        clientId = configuration[$"Authentication:{provider}:ClientId"] ?? "";
        clientSecret = configuration[$"Authentication:{provider}:ClientSecret"] ?? "";
        return !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret);
    }

    private static void Configure(OAuthOptions options, string clientId, string clientSecret, string callbackPath)
    {
        options.ClientId = clientId;
        options.ClientSecret = clientSecret;
        options.SignInScheme = IdentityConstants.ExternalScheme;
        options.CallbackPath = callbackPath;
        options.SaveTokens = false;
    }

    // Google: "sub" é o Id estável; o e-mail só entra se email_verified = true
    public static ExternalUser ReadGoogleUser(JsonElement user)
    {
        string id = user.TryGetProperty("sub", out JsonElement sub) ? sub.GetString() ?? "" : "";
        bool verified = user.TryGetProperty("email_verified", out JsonElement flag) && flag.ValueKind == JsonValueKind.True;
        string? email = verified && user.TryGetProperty("email", out JsonElement mail) ? mail.GetString() : null;
        string? name = user.TryGetProperty("name", out JsonElement display) ? display.GetString() : null;
        return new ExternalUser(id, email, name);
    }

    // GitHub: Id numérico; o e-mail vem de /user/emails (primário e verificado), porque o do perfil pode ser público e não verificado
    public static string? ReadGitHubPrimaryEmail(JsonElement emails)
    {
        if (emails.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (JsonElement entry in emails.EnumerateArray())
        {
            bool primary = entry.TryGetProperty("primary", out JsonElement p) && p.ValueKind == JsonValueKind.True;
            bool verified = entry.TryGetProperty("verified", out JsonElement v) && v.ValueKind == JsonValueKind.True;
            if (primary && verified && entry.TryGetProperty("email", out JsonElement email))
            {
                return email.GetString();
            }
        }

        return null;
    }

    private static async Task AddClaimsAsync(OAuthCreatingTicketContext context, Func<JsonElement, ExternalUser> read)
    {
        using JsonDocument user = await GetJsonAsync(context, context.Options.UserInformationEndpoint);
        AddClaims(context.Identity!, read(user.RootElement));
    }

    private static async Task AddGitHubClaimsAsync(OAuthCreatingTicketContext context)
    {
        using JsonDocument user = await GetJsonAsync(context, context.Options.UserInformationEndpoint);
        using JsonDocument emails = await GetJsonAsync(context, "https://api.github.com/user/emails");

        JsonElement root = user.RootElement;
        string id = root.TryGetProperty("id", out JsonElement number) ? number.GetRawText() : "";
        string? name = root.TryGetProperty("name", out JsonElement display) && display.ValueKind == JsonValueKind.String
            ? display.GetString()
            : root.TryGetProperty("login", out JsonElement login) ? login.GetString() : null;

        AddClaims(context.Identity!, new ExternalUser(id, ReadGitHubPrimaryEmail(emails.RootElement), name));
    }

    private static async Task<JsonDocument> GetJsonAsync(OAuthCreatingTicketContext context, string url)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("RadarNTS", "1.0"));

        using HttpResponseMessage response = await context.Backchannel.SendAsync(request, context.HttpContext.RequestAborted);
        response.EnsureSuccessStatusCode();
        return await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(context.HttpContext.RequestAborted),
            cancellationToken: context.HttpContext.RequestAborted);
    }

    private static void AddClaims(ClaimsIdentity identity, ExternalUser user)
    {
        if (string.IsNullOrWhiteSpace(user.Id))
        {
            throw new InvalidOperationException("O provedor não devolveu o identificador do usuário.");
        }

        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, user.Id));
        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            identity.AddClaim(new Claim(ClaimTypes.Email, user.Email));
        }

        if (!string.IsNullOrWhiteSpace(user.Name))
        {
            identity.AddClaim(new Claim(ClaimTypes.Name, user.Name));
        }
    }
}

