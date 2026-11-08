using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NtRadar.Web.Hosting;
using NtRadar.Web.Tests.Support;
using NtRadar.Worker.Collection;

namespace NtRadar.Web.Tests.Hosting;

// T-604: opções de hospedagem para o Docker Compose (Worker fora da Web, cookies seguros atrás de proxy, migrations)
public class DockerHostingOptionsTests
{
    private static ConfiguredWebApplicationFactory Factory(params (string Key, string Value)[] settings) =>
        new(settings.ToDictionary(s => s.Key, s => (string?)s.Value));

    [Fact]
    public void CollectionWorker_ByDefault_RunsInsideTheWeb()
    {
        using ConfiguredWebApplicationFactory factory = Factory();

        Assert.Contains(factory.Services.GetServices<IHostedService>(), service => service is CollectionWorker);
    }

    [Fact]
    public void CollectionWorker_WithRunInWebFalse_IsNotRegistered()
    {
        using ConfiguredWebApplicationFactory factory = Factory(("Worker:RunInWeb", "false"));

        Assert.DoesNotContain(factory.Services.GetServices<IHostedService>(), service => service is CollectionWorker);
    }

    [Fact]
    public void Cookies_ByDefault_FollowTheRequestScheme()
    {
        using ConfiguredWebApplicationFactory factory = Factory();

        Assert.Equal(CookieSecurePolicy.SameAsRequest, ApplicationCookie(factory).Cookie.SecurePolicy);
        Assert.Equal(CookieSecurePolicy.SameAsRequest, factory.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value.Cookie.SecurePolicy);
    }

    [Fact]
    public void Cookies_WithSecureAlways_AreAlwaysSecure()
    {
        using ConfiguredWebApplicationFactory factory = Factory(("Cookies:SecureAlways", "true"));

        Assert.Equal(CookieSecurePolicy.Always, ApplicationCookie(factory).Cookie.SecurePolicy);
        Assert.Equal(CookieSecurePolicy.Always, factory.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value.Cookie.SecurePolicy);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("false", false)]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    public void DatabaseMigration_ShouldMigrate_OnlyWhenExplicitlyEnabled(string? value, bool expected)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DatabaseMigration.MigrateOnStartupKey] = value })
            .Build();

        Assert.Equal(expected, DatabaseMigration.ShouldMigrate(configuration));
    }

    [Fact]
    public async Task DatabaseMigration_WhenDisabled_DoesNotTouchTheDatabase()
    {
        // Sem a opção a Web sobe sem banco (connection string vazia): se tentasse migrar, falharia
        using ConfiguredWebApplicationFactory factory = Factory();

        await DatabaseMigration.MigrateIfEnabledAsync(factory.Services, factory.Services.GetRequiredService<IConfiguration>());
    }

    private static CookieAuthenticationOptions ApplicationCookie(ConfiguredWebApplicationFactory factory) =>
        factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
}
