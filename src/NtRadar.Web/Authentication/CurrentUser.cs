using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using NtRadar.Application.Interfaces;

namespace NtRadar.Web.Authentication;

// Implementação do ICurrentUser para a Web (scoped): Id do usuário logado a partir do claim NameIdentifier
// Nos componentes (SSR ou circuito interativo) o AuthenticationStateProvider tem o usuário;
// fora deles (endpoints, middlewares) o provider não foi inicializado e o usuário vem do HttpContext
public sealed class CurrentUser(
    AuthenticationStateProvider authenticationStateProvider,
    IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid? UserId => ReadUserId(ResolvePrincipal());

    private ClaimsPrincipal? ResolvePrincipal()
    {
        try
        {
            // No Blazor Server o estado já está resolvido (Task concluída); não bloqueia esperando um estado pendente
            Task<AuthenticationState> state = authenticationStateProvider.GetAuthenticationStateAsync();
            if (state.IsCompletedSuccessfully)
            {
                return state.Result.User;
            }
        }
        catch (InvalidOperationException)
        {
            // ServerAuthenticationStateProvider antes de SetAuthenticationState: não estamos dentro de um componente
        }

        return httpContextAccessor.HttpContext?.User;
    }

    private static Guid? ReadUserId(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        string? value = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out Guid userId) ? userId : null;
    }
}
