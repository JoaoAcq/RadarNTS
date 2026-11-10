using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace NtRadar.Web.Tests.Support;

// Web real com todo request autenticado por um usuário fixo de teste (sem banco do Identity):
// as páginas exigem login, então os testes de renderização das páginas usam esta factory.
// Só o esquema de autenticação padrão é trocado; o desafio (redirecionar ao login) continua o cookie do Identity
public sealed class SignedInWebApplicationFactory : RadarWebApplicationFactory
{
    public const string Scheme = "TestUser";
    public const string Email = "usuario.teste@exemplo.com";
    public static readonly Guid UserId = Guid.Parse("8c1f4a7e-2b3d-4e5f-9a6b-7c8d9e0f1a2b");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestUserHandler>(Scheme, _ => { });
            services.PostConfigure<AuthenticationOptions>(options => options.DefaultAuthenticateScheme = Scheme);
        });
    }

    private sealed class TestUserHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            ClaimsIdentity identity = new(
                [
                    new Claim(ClaimTypes.NameIdentifier, UserId.ToString()),
                    new Claim(ClaimTypes.Name, Email),
                    new Claim(ClaimTypes.Email, Email),
                ],
                SignedInWebApplicationFactory.Scheme);

            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SignedInWebApplicationFactory.Scheme)));
        }
    }
}
