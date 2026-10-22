using Microsoft.AspNetCore.Components;

namespace NtRadar.Web.Authentication;

// Redirecionamento das páginas de conta (SSR): sempre para um caminho local, nunca para outro host
// Com BlazorDisableThrowNavigationException a navegação não lança exceção: quem chama deve retornar logo em seguida
public sealed class IdentityRedirectManager(NavigationManager navigationManager)
{
    public void RedirectTo(string? returnUrl) => navigationManager.NavigateTo(LocalReturnUrl.Normalize(returnUrl));
}
