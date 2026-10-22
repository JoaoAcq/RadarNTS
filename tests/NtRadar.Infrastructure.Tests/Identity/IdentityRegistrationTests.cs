using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NtRadar.Infrastructure.Identity;

namespace NtRadar.Infrastructure.Tests.Identity;

// T-105: registro do ASP.NET Core Identity no AddInfrastructure (sem banco: a connection string não tem credenciais)
public sealed class IdentityRegistrationTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public IdentityRegistrationTests()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=ntradar_identity_tests",
            })
            .Build();

        _provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        _scope = _provider.CreateScope();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public void UserManager_Resolves_WithEntityFrameworkStore()
    {
        UserManager<ApplicationUser> userManager = _scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        Assert.True(userManager.SupportsUserPassword);
        Assert.True(userManager.SupportsUserLockout);
        Assert.True(userManager.SupportsUserRole);
    }

    [Fact]
    public void RoleManager_Resolves()
    {
        Assert.NotNull(_scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>());
    }

    [Fact]
    public void SignInManager_Resolves_WithoutAuthenticationSchemes()
    {
        // O SignInManager só precisa do núcleo de autenticação; os esquemas (cookies) são registrados na Web
        Assert.NotNull(_scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>());
    }

    [Fact]
    public void AddInfrastructure_PassesContainerValidation()
    {
        // Como a Web em Development: ValidateOnBuild falha se algum serviço registrado não puder ser montado
        IConfiguration configuration = new ConfigurationBuilder().Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddInfrastructure(configuration);

        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(provider);
    }

    [Fact]
    public void PasswordPolicy_IsTheChosenOne()
    {
        PasswordOptions password = _provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Password;

        Assert.Equal(8, password.RequiredLength);
        Assert.True(password.RequireDigit);
        Assert.True(password.RequireLowercase);
        Assert.True(password.RequireUppercase);
        Assert.False(password.RequireNonAlphanumeric);
    }

    [Fact]
    public void SignIn_DoesNotRequireConfirmedAccount_AndEmailIsUnique()
    {
        IdentityOptions options = _provider.GetRequiredService<IOptions<IdentityOptions>>().Value;

        // Ainda não há envio de e-mail: confirmar a conta bloquearia todo login
        Assert.False(options.SignIn.RequireConfirmedAccount);
        Assert.False(options.SignIn.RequireConfirmedEmail);
        Assert.True(options.User.RequireUniqueEmail);
    }

    [Theory]
    [InlineData("Senha123", true)]
    [InlineData("senha123", false)]
    [InlineData("SENHA123", false)]
    [InlineData("SenhaSemDigito", false)]
    [InlineData("Sen123", false)]
    // Limite do comprimento: 7 caracteres atendendo às demais regras é inválido; 8 é válido, com ou sem caractere especial
    [InlineData("Senha12", false)]
    [InlineData("Senha12!", true)]
    [InlineData("Senha1234", true)]
    public async Task PasswordValidators_ApplyThePolicy(string password, bool expectedValid)
    {
        UserManager<ApplicationUser> userManager = _scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser user = new() { UserName = "usuario@example.com", Email = "usuario@example.com" };

        bool valid = true;
        foreach (IPasswordValidator<ApplicationUser> validator in userManager.PasswordValidators)
        {
            valid &= (await validator.ValidateAsync(userManager, user, password)).Succeeded;
        }

        Assert.Equal(expectedValid, valid);
    }
}
