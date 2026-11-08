using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NtRadar.Web.Hosting;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Hosting;

// Seed de desenvolvimento na subida da Web (T-407): só em Development, com connection string e sem a chave desligada;
// banco indisponível não impede a aplicação de subir
public class DevelopmentSeedingTests
{
    private const string ConnectionStringKey = "ConnectionStrings:Default";
    private const string SeedLogCategory = "NtRadar.Web.DevelopmentSeeding";

    private static IConfiguration Config(string? connectionString, string? enabled)
    {
        Dictionary<string, string?> values = [];
        if (connectionString is not null)
        {
            values[ConnectionStringKey] = connectionString;
        }

        if (enabled is not null)
        {
            values[DevelopmentSeeding.EnabledKey] = enabled;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Theory]
    [InlineData("Development", "Host=x", null, true)]
    [InlineData("Development", "Host=x", "true", true)]
    [InlineData("Development", "Host=x", "false", false)]
    [InlineData("Development", null, null, false)]
    [InlineData("Development", "  ", null, false)]
    [InlineData("Production", "Host=x", null, false)]
    [InlineData("Staging", "Host=x", "true", false)]
    public void ShouldSeed_OnlyInDevelopmentWithConnectionStringAndNotDisabled(string environment, string? connectionString, string? enabled, bool expected)
    {
        bool result = DevelopmentSeeding.ShouldSeed(new FakeEnvironment(environment), Config(connectionString, enabled));

        Assert.Equal(expected, result);
    }

    // A factory dos testes liga a connection string, mas o seed fica desligado: sobe sem tentar o banco
    [Fact]
    public void Factory_WithConnectionString_StartsWithoutSeeding()
    {
        using SeedProbeFactory factory = new(seedEnabled: false);

        using HttpClient client = factory.CreateClient();

        Assert.DoesNotContain(factory.Logs.Messages, entry => entry.Category == SeedLogCategory);
    }

    // Seed ligado e banco inalcançável: a aplicação sobe e registra só um aviso
    [Fact]
    public void Factory_WithSeedEnabledAndUnreachableDatabase_StillStartsAndLogsAWarning()
    {
        using SeedProbeFactory factory = new(seedEnabled: true);

        using HttpClient client = factory.CreateClient();

        Assert.Contains(factory.Logs.Messages, entry => entry.Category == SeedLogCategory && entry.Level == LogLevel.Warning);
    }

    public sealed class SeedProbeFactory(bool seedEnabled) : RadarWebApplicationFactory
    {
        public LogCapture Logs { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            // Adicionada depois da base: vence o DevelopmentSeed:Enabled=false dela
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    [ConnectionStringKey] = "Host=localhost;Port=1;Database=radar_tests_never_used;Timeout=2;Command Timeout=2",
                    [DevelopmentSeeding.EnabledKey] = seedEnabled ? "true" : "false",
                }));

            builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        }
    }

    public sealed class LogCapture : ILoggerProvider
    {
        private readonly List<(string Category, LogLevel Level)> _messages = [];

        public IReadOnlyList<(string Category, LogLevel Level)> Messages
        {
            get
            {
                lock (_messages)
                {
                    return [.. _messages];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(categoryName, this);

        public void Dispose()
        {
        }

        private sealed class CaptureLogger(string category, LogCapture owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (owner._messages)
                {
                    owner._messages.Add((category, logLevel));
                }
            }
        }
    }

    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "NtRadar.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
