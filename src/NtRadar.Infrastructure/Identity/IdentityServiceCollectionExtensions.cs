using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Infrastructure.Persistence;

namespace NtRadar.Infrastructure.Identity;

public static class IdentityServiceCollectionExtensions
{
    // Registra o núcleo do ASP.NET Core Identity (usuário Guid, papéis, store EF Core no NtRadarDbContext, SignInManager e tokens)
    // Não registra autenticação/cookies nem páginas: isso é da Web (AddAuthentication + AddIdentityCookies)
    // Avisos para a Web:
    // - não registrar AddDataProtection de novo com outra configuração (nome da aplicação, local das chaves; ver AddNtRadarDataProtection):
    //   os tokens e os cookies precisam do mesmo conjunto de chaves; ajustes de Data Protection ficam aqui
    // - o esquema do Identity está fixo na Version1 (NtRadarDbContext.SchemaVersion): não há tabela de passkeys,
    //   então não copiar as páginas de passkey do template do .NET 10
    public static IServiceCollection AddIdentityPersistence(this IServiceCollection services)
    {
        // Tokens padrão (redefinição de senha, troca de e-mail) usam Data Protection; o registro é idempotente
        // (AddAuthentication na Web também o chama). No Docker (Fase 6) as chaves precisam de armazenamento persistente
        services.AddDataProtection();

        // Núcleo de autenticação (IAuthenticationSchemeProvider etc.), sem nenhum esquema: o SignInManager depende dele
        // e o container precisa passar no ValidateOnBuild mesmo antes de a Web registrar os cookies (registro idempotente)
        services.AddAuthenticationCore();

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                // Senha: mínimo 8, com dígito, minúscula e maiúscula; caractere especial opcional (comprimento pesa mais que símbolo)
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;

                // Ainda não há envio de e-mail: exigir confirmação impediria qualquer login
                options.SignIn.RequireConfirmedAccount = false;
                options.SignIn.RequireConfirmedEmail = false;

                // O e-mail identifica a conta (login por e-mail na Web)
                options.User.RequireUniqueEmail = true;

                // Bloqueio por tentativas: padrão do Identity (5 tentativas, 5 minutos), também para usuários novos
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<NtRadarDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        return services;
    }
}
