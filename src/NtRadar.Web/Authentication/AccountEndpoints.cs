using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using NtRadar.Infrastructure.Identity;

namespace NtRadar.Web.Authentication;

// Endpoints de conta que não são páginas: só o logout (POST do botão "Sair" do layout)
// O parâmetro [FromForm] faz o endpoint exigir o token antiforgery (UseAntiforgery valida antes de executar)
public static class AccountEndpoints
{
    public const string LogoutPath = "/Account/Logout";

    public static IEndpointConventionBuilder MapAccountEndpoints(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost(LogoutPath, async (SignInManager<ApplicationUser> signInManager, [FromForm] string? returnUrl) =>
        {
            await signInManager.SignOutAsync();
            return TypedResults.LocalRedirect(LocalReturnUrl.Normalize(returnUrl));
        });
}
