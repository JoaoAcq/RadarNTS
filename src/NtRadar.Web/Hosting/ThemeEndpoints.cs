using Microsoft.AspNetCore.Mvc;
using NtRadar.Web.Authentication;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Hosting;

// POST /Preferences/Theme: grava a escolha de tema em cookie e volta para a página (formulário do ThemeToggle).
// Funciona com SSR estático e sem JS; o App.razor lê o cookie e já renderiza <html data-theme>.
// Os parâmetros [FromForm] fazem o endpoint exigir o token antiforgery (UseAntiforgery valida antes de executar).
public static class ThemeEndpoints
{
    public const string Path = "/Preferences/Theme";

    // action do formulário, relativa à <base href="/">
    public const string FormAction = "Preferences/Theme";

    private static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(365);

    public static IEndpointConventionBuilder MapThemeEndpoints(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost(Path, (HttpContext context, [FromForm] string? theme, [FromForm] string? returnUrl) =>
        {
            if (!ThemePreference.TryParseChoice(theme, out ThemeMode mode))
            {
                return Results.BadRequest();
            }

            CookieOptions options = new()
            {
                Path = "/",
                HttpOnly = true,                  // só o servidor lê; nenhum JS precisa do valor
                SameSite = SameSiteMode.Lax,
                Secure = context.Request.IsHttps,
                IsEssential = true,               // preferência de interface pedida pelo usuário, não rastreamento
            };

            if (mode == ThemeMode.System)
            {
                // Seguir o sistema = sem cookie (e sem data-theme)
                context.Response.Cookies.Delete(ThemePreference.CookieName, options);
            }
            else
            {
                options.MaxAge = CookieLifetime;
                options.Expires = DateTimeOffset.UtcNow.Add(CookieLifetime);
                context.Response.Cookies.Append(ThemePreference.CookieName, ThemePreference.ToValue(mode), options);
            }

            return Results.LocalRedirect(LocalReturnUrl.Normalize(returnUrl));
        });
}
