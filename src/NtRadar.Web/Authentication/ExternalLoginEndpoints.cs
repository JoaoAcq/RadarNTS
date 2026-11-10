using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using NtRadar.Infrastructure.Identity;

namespace NtRadar.Web.Authentication;

// Login externo (F-001): POST /Account/ExternalLogin (botão do provedor, com antiforgery) redireciona ao provedor;
// GET /Account/ExternalLogin/Callback recebe a volta (depois do /signin-google ou /signin-github) e decide:
// 1. login já vinculado -> entra;
// 2. e-mail verificado sem conta -> cria a conta (sem senha), vincula e entra;
// 3. e-mail que já tem conta -> recusa e pede o login com senha (vínculo automático por e-mail permitiria tomar a
//    conta de outra pessoa se um provedor errasse a verificação);
// 4. provedor sem e-mail verificado -> recusa.
// As recusas voltam ao Entrar com ?erro=<código> (ExternalLoginErrors traduz o código em mensagem).
public static class ExternalLoginEndpoints
{
    public const string LoginPath = "/Account/ExternalLogin";
    public const string CallbackPath = "/Account/ExternalLogin/Callback";

    public static void MapExternalLoginEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // [FromForm] faz o endpoint exigir o token antiforgery (UseAntiforgery valida antes de executar)
        endpoints.MapPost(LoginPath, async (
            HttpContext context,
            SignInManager<ApplicationUser> signInManager,
            [FromForm] string? provider,
            [FromForm] string? returnUrl) =>
        {
            var schemes = await signInManager.GetExternalAuthenticationSchemesAsync();
            if (string.IsNullOrWhiteSpace(provider) || !schemes.Any(scheme => scheme.Name == provider))
            {
                return Results.BadRequest();
            }

            string callback = $"{CallbackPath}?returnUrl={Uri.EscapeDataString(LocalReturnUrl.Normalize(returnUrl))}";
            var properties = signInManager.ConfigureExternalAuthenticationProperties(provider, callback);
            return Results.Challenge(properties, [provider]);
        });

        endpoints.MapGet(CallbackPath, async (
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager,
            ILoggerFactory loggerFactory,
            string? returnUrl) =>
        {
            ExternalLoginInfo? info = await signInManager.GetExternalLoginInfoAsync();
            if (info is null)
            {
                return LoginWithError(ExternalLoginErrors.Failed);
            }

            ExternalLoginOutcome outcome = await SignInAsync(signInManager, userManager, info);
            await signInManager.Context.SignOutAsync(IdentityConstants.ExternalScheme);

            if (outcome != ExternalLoginOutcome.SignedIn && outcome != ExternalLoginOutcome.Created)
            {
                loggerFactory.CreateLogger(typeof(ExternalLoginEndpoints)).LogInformation(
                    "Login externo recusado ({Provider}): {Outcome}.", info.LoginProvider, outcome);
                return LoginWithError(ExternalLoginErrors.CodeFor(outcome));
            }

            return Results.LocalRedirect(LocalReturnUrl.Normalize(returnUrl));
        });
    }

    // Decide e executa o login externo; separado do endpoint para os testes
    public static async Task<ExternalLoginOutcome> SignInAsync(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        ExternalLoginInfo info)
    {
        Microsoft.AspNetCore.Identity.SignInResult result = await signInManager.ExternalLoginSignInAsync(
            info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);
        if (result.Succeeded)
        {
            return ExternalLoginOutcome.SignedIn;
        }

        if (result.IsLockedOut || result.IsNotAllowed)
        {
            return ExternalLoginOutcome.NotAllowed;
        }

        string? email = info.Principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
        {
            return ExternalLoginOutcome.MissingEmail;
        }

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return ExternalLoginOutcome.EmailInUse;
        }

        // E-mail verificado pelo provedor: a conta nasce confirmada e sem senha
        ApplicationUser user = new() { UserName = email, Email = email, EmailConfirmed = true };
        IdentityResult created = await userManager.CreateAsync(user);
        if (!created.Succeeded)
        {
            return ExternalLoginOutcome.Failed;
        }

        IdentityResult linked = await userManager.AddLoginAsync(user, info);
        if (!linked.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return ExternalLoginOutcome.Failed;
        }

        await signInManager.SignInAsync(user, isPersistent: false, info.LoginProvider);
        return ExternalLoginOutcome.Created;
    }

    private static IResult LoginWithError(string code) => Results.LocalRedirect($"/Account/Login?erro={code}");
}
