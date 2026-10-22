using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using NtRadar.Web.Authentication;

namespace NtRadar.Web.Tests.Authentication;

// ICurrentUser da Web: Id (Guid) do claim NameIdentifier do usuário autenticado, ou null
public class CurrentUserTests
{
    private static readonly Guid UserId = Guid.Parse("3f2b8c1e-6a4d-4e0f-9b7a-1c2d3e4f5a6b");

    [Fact]
    public void AuthenticatedPrincipal_ReturnsUserId()
    {
        CurrentUser currentUser = Create(Authenticated(UserId.ToString()));

        Assert.Equal(UserId, currentUser.UserId);
    }

    [Fact]
    public void AnonymousPrincipal_ReturnsNull()
    {
        CurrentUser currentUser = Create(new ClaimsPrincipal(new ClaimsIdentity()));

        Assert.Null(currentUser.UserId);
    }

    [Fact]
    public void UnauthenticatedIdentityWithClaim_ReturnsNull()
    {
        // Claim presente, mas identidade sem esquema de autenticação: não conta como logado
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, UserId.ToString())]);

        CurrentUser currentUser = Create(new ClaimsPrincipal(identity));

        Assert.Null(currentUser.UserId);
    }

    [Fact]
    public void NonGuidIdentifier_ReturnsNull()
    {
        CurrentUser currentUser = Create(Authenticated("nao-e-guid"));

        Assert.Null(currentUser.UserId);
    }

    [Fact]
    public void ProviderNotInitialized_FallsBackToHttpContextUser()
    {
        // Fora de um componente (ex.: endpoint mínimo) o provider do Blazor ainda não recebeu o estado
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = Authenticated(UserId.ToString()) } };

        var currentUser = new CurrentUser(new UninitializedAuthenticationStateProvider(), accessor);

        Assert.Equal(UserId, currentUser.UserId);
    }

    [Fact]
    public void ProviderNotInitializedAndNoHttpContext_ReturnsNull()
    {
        var currentUser = new CurrentUser(new UninitializedAuthenticationStateProvider(), new HttpContextAccessor());

        Assert.Null(currentUser.UserId);
    }

    private static CurrentUser Create(ClaimsPrincipal user) =>
        new(new FixedAuthenticationStateProvider(user), new HttpContextAccessor());

    private static ClaimsPrincipal Authenticated(string nameIdentifier) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, nameIdentifier)], authenticationType: "Teste"));

    private sealed class FixedAuthenticationStateProvider(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(user));
    }

    // Igual ao ServerAuthenticationStateProvider antes de SetAuthenticationState
    private sealed class UninitializedAuthenticationStateProvider : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            throw new InvalidOperationException("GetAuthenticationStateAsync was called before SetAuthenticationState.");
    }
}
