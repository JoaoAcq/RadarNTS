using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Analysis;
using NtRadar.Infrastructure.Ai;
using NtRadar.Infrastructure.Ai.Gemini;

namespace NtRadar.Infrastructure.Tests.Ai;

// Registro do INoteAnalyzer (T-302): a aplicação sobe sem chave; a falta dela só aparece ao analisar
public sealed class NoteAnalyzerRegistrationTests
{
    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        settings["ConnectionStrings:Default"] = "Host=localhost;Database=ntradar_registration_tests";
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
    }

    private static NoteAnalysisRequest Request()
    {
        return new NoteAnalysisRequest("2026.001", "1.00", "NFE", null, new PdfText([new PdfPage(1, "Texto.")]));
    }

    [Fact]
    public void AddInfrastructure_BindsDefaultsWhenTheSectionIsMissing()
    {
        using var provider = Build([]);

        var options = provider.GetRequiredService<IOptions<NoteAnalyzerOptions>>().Value;

        Assert.Equal("Gemini", options.Provider);
        Assert.Equal(NoteAnalyzerOptions.DefaultModel, options.Model);
        Assert.Equal("gemini-2.5-flash", NoteAnalyzerOptions.DefaultModel);
        Assert.Null(options.ApiKey);
        Assert.Equal(TimeSpan.FromSeconds(120), options.Timeout);
        Assert.Equal(120_000, options.MaxInputCharacters);
    }

    [Fact]
    public async Task AddInfrastructure_WithoutApiKey_ResolvesButFailsClearlyOnUse()
    {
        using var provider = Build([]);
        using var scope = provider.CreateScope();

        var analyzer = scope.ServiceProvider.GetRequiredService<INoteAnalyzer>();

        Assert.IsType<UnconfiguredNoteAnalyzer>(analyzer);
        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => analyzer.AnalyzeAsync(Request(), CancellationToken.None));
        Assert.Equal(AnalysisFailureReason.NotConfigured, exception.Reason);
        Assert.Contains("NoteAnalyzer:ApiKey", exception.Message);
        Assert.Contains("user-secrets", exception.Message);
    }

    [Fact]
    public async Task AddInfrastructure_WithUnknownProvider_ResolvesButFailsClearlyOnUse()
    {
        using var provider = Build(new() { ["NoteAnalyzer:Provider"] = "Outro", ["NoteAnalyzer:ApiKey"] = "test-key-not-real" });

        var analyzer = provider.GetRequiredService<INoteAnalyzer>();

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => analyzer.AnalyzeAsync(Request(), CancellationToken.None));
        Assert.Equal(AnalysisFailureReason.NotConfigured, exception.Reason);
        Assert.Contains("Outro", exception.Message);
        Assert.Contains("NoteAnalyzer:Provider", exception.Message);
    }

    [Fact]
    public void AddInfrastructure_WithApiKey_ResolvesTheGeminiAnalyzerWithConfiguredTimeoutAndModel()
    {
        using var provider = Build(new()
        {
            ["NoteAnalyzer:Provider"] = "gemini",
            ["NoteAnalyzer:ApiKey"] = "test-key-not-real",
            ["NoteAnalyzer:Model"] = "gemini-custom",
            ["NoteAnalyzer:Timeout"] = "00:00:45",
            ["NoteAnalyzer:MaxInputCharacters"] = "5000",
        });

        var analyzer = Assert.IsType<GeminiNoteAnalyzer>(provider.GetRequiredService<INoteAnalyzer>());

        Assert.Equal("gemini-custom", analyzer.Model);
        Assert.Equal(TimeSpan.FromSeconds(45), analyzer.Timeout);
        Assert.Equal(5000, provider.GetRequiredService<IOptions<NoteAnalyzerOptions>>().Value.MaxInputCharacters);
    }

    // Revisão da T-302: a falha vem na Task, não como exceção síncrona da chamada
    [Fact]
    public void UnconfiguredNoteAnalyzer_ReturnsAFaultedTask()
    {
        var analyzer = new UnconfiguredNoteAnalyzer("sem chave");

        var task = analyzer.AnalyzeAsync(Request(), CancellationToken.None);

        Assert.True(task.IsFaulted);
        var exception = Assert.IsType<AnalysisFailedException>(task.Exception!.InnerException);
        Assert.Equal(AnalysisFailureReason.NotConfigured, exception.Reason);
    }
}
