using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace NtRadar.Web.Tests.Support;

// Estado de autenticação do circuito de mentira: logado (claim NameIdentifier com o Id) ou anônimo (userId nulo)
public sealed class FakeAuthenticationStateProvider(Guid? userId) : AuthenticationStateProvider
{
    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        ClaimsIdentity identity = userId is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString())], "test");
        return Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
    }
}
