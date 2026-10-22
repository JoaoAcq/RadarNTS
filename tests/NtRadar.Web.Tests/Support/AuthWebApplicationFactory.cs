using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NtRadar.Infrastructure.Identity;

namespace NtRadar.Web.Tests.Support;

// Sobe a Web real com os stores do Identity apontando para um banco EF Core InMemory (um por factory)
// Só os stores de usuário e papel são trocados: cookies, SignInManager, páginas e middlewares são os da aplicação
// A base desliga a coleta (Collector:Enabled=false e sem CollectionWorker)
public sealed class AuthWebApplicationFactory : RadarWebApplicationFactory
{
    private readonly string _databaseName = $"radar-web-tests-{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureTestServices(services =>
        {
            services.AddDbContext<IdentityTestStore>(options => options.UseInMemoryDatabase(_databaseName));

            services.RemoveAll<IUserStore<ApplicationUser>>();
            services.AddScoped<IUserStore<ApplicationUser>, UserStore<ApplicationUser, IdentityRole<Guid>, IdentityTestStore, Guid>>();

            services.RemoveAll<IRoleStore<IdentityRole<Guid>>>();
            services.AddScoped<IRoleStore<IdentityRole<Guid>>, RoleStore<IdentityRole<Guid>, IdentityTestStore, Guid>>();
        });
    }
}
