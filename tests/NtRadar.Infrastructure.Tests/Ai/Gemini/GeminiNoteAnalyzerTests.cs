using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Analysis;
using NtRadar.Domain.Enums;
using NtRadar.Infrastructure.Ai;
using NtRadar.Infrastructure.Ai.Gemini;

namespace NtRadar.Infrastructure.Tests.Ai.Gemini;

// Provedor Gemini (T-302) com handler falso: nenhum teste acessa a rede nem usa chave real
public sealed class GeminiNoteAnalyzerTests
{
    private const string TestKey = "test-key-not-real";

    private const string AnalysisJson = """
        {
          "headline": "Novo grupo de totais",
          "summary": "Cria um grupo de totais.",
          "objective": "Padronizar totais.",
          "impact": "medium",
          "keyPoints": ["Grupo novo"],
          "milestones": [
            { "date": "2026-11-03", "type": "homologation", "description": "Homologação", "sourceExcerpt": "Homologação: 03/11/2026" }
          ],
          "developerAnalysis": { "overview": "Ajustar o XML.", "changes": [] },
          "documentation": []
        }
        """;

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            return respond(request);
        }
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("inalcançável");
        }
    }

    private static NoteAnalysisRequest Request()
    {
        return new NoteAnalysisRequest(
            "2026.001",
            "1.00",
            "NFE",
            "Totais",
            new PdfText([new PdfPage(1, "Texto da página um."), new PdfPage(2, "Homologação: 03/11/2026")]));
    }

    private static NoteAnalyzerOptions Options(string model = "gemini-test-model")
    {
        return new NoteAnalyzerOptions { ApiKey = TestKey, Model = model, MaxInputCharacters = 10_000 };
    }

    private static GeminiNoteAnalyzer Analyzer(HttpMessageHandler handler, NoteAnalyzerOptions? options = null)
    {
        var resolved = options ?? Options();
        var client = new HttpClient(handler) { Timeout = resolved.Timeout };
        return new GeminiNoteAnalyzer(client, Microsoft.Extensions.Options.Options.Create(resolved));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json)
    {
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private static string GeminiResponse(string text, string finishReason = "STOP", string modelVersion = "gemini-test-model-001")
    {
        var response = new JsonObject
        {
            ["candidates"] = new JsonArray(new JsonObject
            {
                ["content"] = new JsonObject
                {
                    ["role"] = "model",
                    ["parts"] = new JsonArray(new JsonObject { ["text"] = text }),
                },
                ["finishReason"] = finishReason,
            }),
            ["modelVersion"] = modelVersion,
        };
        return response.ToJsonString();
    }

    [Fact]
    public async Task AnalyzeAsync_PostsToTheConfiguredModelWithTheKeyInTheHeaderOnly()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse(AnalysisJson)));

        await Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-test-model:generateContent",
            request.RequestUri!.AbsoluteUri);
        Assert.Equal(TestKey, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
        Assert.DoesNotContain(TestKey, request.RequestUri.AbsoluteUri, StringComparison.Ordinal);
        Assert.DoesNotContain("key=", request.RequestUri.Query, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TestKey, handler.Bodies[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnalyzeAsync_AcceptsModelNameWithModelsPrefix()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse(AnalysisJson)));

        await Analyzer(handler, Options("models/gemini-other")).AnalyzeAsync(Request(), CancellationToken.None);

        Assert.EndsWith("/v1beta/models/gemini-other:generateContent", handler.Requests[0].RequestUri!.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnalyzeAsync_SendsThePromptJsonModeSchemaAndLowTemperature()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse(AnalysisJson)));

        await Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Bodies[0]);
        var root = body.RootElement;

        var systemText = root.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString();
        Assert.Contains("português do Brasil", systemText);

        var userText = root.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString();
        Assert.Contains("2026.001", userText);
        Assert.Contains("--- Página 2 ---\nHomologação: 03/11/2026", userText);
        Assert.Equal("user", root.GetProperty("contents")[0].GetProperty("role").GetString());

        var config = root.GetProperty("generationConfig");
        Assert.Equal("application/json", config.GetProperty("responseMimeType").GetString());
        Assert.True(config.GetProperty("temperature").GetDouble() <= 0.3);

        var schema = config.GetProperty("responseSchema");
        Assert.Equal("OBJECT", schema.GetProperty("type").GetString());
        var properties = schema.GetProperty("properties");
        foreach (var name in new[] { "headline", "summary", "objective", "impact", "keyPoints", "milestones", "developerAnalysis", "documentation" })
        {
            Assert.True(properties.TryGetProperty(name, out _), $"schema sem {name}");
        }

        var milestone = properties.GetProperty("milestones").GetProperty("items");
        var required = milestone.GetProperty("required").EnumerateArray().Select(item => item.GetString()).ToArray();
        Assert.Contains("sourceExcerpt", required);
        var types = milestone.GetProperty("properties").GetProperty("type").GetProperty("enum").EnumerateArray().Select(item => item.GetString());
        Assert.Equal(["homologation", "production", "mandatory"], types);
        var impacts = properties.GetProperty("impact").GetProperty("enum").EnumerateArray().Select(item => item.GetString());
        Assert.Equal(["low", "medium", "high"], impacts);
    }

    [Fact]
    public async Task AnalyzeAsync_With200_ReturnsTheTypedResultModelAndRawJson()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse(AnalysisJson)));

        var result = await Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None);

        Assert.Equal(ImpactLevel.Medium, result.Content.Impact);
        Assert.Equal("Cria um grupo de totais.", result.Content.Summary);
        var milestone = Assert.Single(result.Content.Milestones);
        Assert.Equal(new DateOnly(2026, 11, 3), milestone.Date);
        Assert.Equal("Homologação: 03/11/2026", milestone.SourceExcerpt);
        Assert.Equal("gemini-test-model-001", result.ModelName);
        Assert.Equal(AnalysisJson.Trim(), result.RawJson);
        Assert.Empty(result.Issues);
        Assert.False(result.InputTruncated);
    }

    [Fact]
    public async Task AnalyzeAsync_WithoutModelVersion_UsesTheConfiguredModelName()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse(AnalysisJson, modelVersion: "")));

        var result = await Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None);

        Assert.Equal("gemini-test-model", result.ModelName);
    }

    [Fact]
    public async Task AnalyzeAsync_With429_ThrowsTransientRateLimitedWithRetryAfter()
    {
        var handler = new FakeHandler(_ =>
        {
            var response = Json(HttpStatusCode.TooManyRequests, """{ "error": { "code": 429, "message": "Resource has been exhausted", "status": "RESOURCE_EXHAUSTED" } }""");
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return response;
        });

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.RateLimited, exception.Reason);
        Assert.True(exception.IsTransient);
        Assert.Equal(TimeSpan.FromSeconds(30), exception.RetryAfter);
        Assert.Contains("limite", exception.Message);
        Assert.Contains("Resource has been exhausted", exception.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task AnalyzeAsync_With5xx_ThrowsTransientProviderUnavailable(HttpStatusCode status)
    {
        var handler = new FakeHandler(_ => Json(status, "{}"));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.ProviderUnavailable, exception.Reason);
        Assert.True(exception.IsTransient);
        Assert.Contains(((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture), exception.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task AnalyzeAsync_WithOther4xx_ThrowsProviderRejectedMentioningTheModelAndTheKeySetting(HttpStatusCode status)
    {
        var handler = new FakeHandler(_ => Json(status, """{ "error": { "message": "API key not valid." } }"""));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.ProviderRejected, exception.Reason);
        Assert.False(exception.IsTransient);
        Assert.Contains("gemini-test-model", exception.Message);
        Assert.Contains("NoteAnalyzer:", exception.Message);
        Assert.Contains("API key not valid.", exception.Message);
        Assert.DoesNotContain(TestKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnalyzeAsync_WithEmptyCandidates_ThrowsInvalidOutput()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, """{ "candidates": [] }"""));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.InvalidOutput, exception.Reason);
        Assert.Contains("sem candidatos", exception.Message);
    }

    [Fact]
    public async Task AnalyzeAsync_WhenThePromptIsBlocked_ThrowsContentBlocked()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, """{ "promptFeedback": { "blockReason": "SAFETY" } }"""));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.ContentBlocked, exception.Reason);
        Assert.Contains("SAFETY", exception.Message);
    }

    [Fact]
    public async Task AnalyzeAsync_WhenTheCandidateIsBlocked_ThrowsContentBlocked()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, """{ "candidates": [ { "finishReason": "SAFETY" } ] }"""));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.ContentBlocked, exception.Reason);
        Assert.Contains("SAFETY", exception.Message);
    }

    [Fact]
    public async Task AnalyzeAsync_WhenTheAnswerIsCutByMaxTokens_ThrowsInvalidOutput()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse("{ \"headline\": \"T", finishReason: "MAX_TOKENS")));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.InvalidOutput, exception.Reason);
        Assert.Contains("MAX_TOKENS", exception.Message);
    }

    [Fact]
    public async Task AnalyzeAsync_WithMalformedAnalysisJson_ThrowsInvalidOutput()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse("não é json")));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.InvalidOutput, exception.Reason);
    }

    [Fact]
    public async Task AnalyzeAsync_WithNonJsonEnvelope_ThrowsInvalidOutput()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>erro</html>") });

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.InvalidOutput, exception.Reason);
    }

    [Fact]
    public async Task AnalyzeAsync_WhenTheTimeoutExpires_ThrowsTransientProviderUnavailable()
    {
        var options = Options();
        options.Timeout = TimeSpan.FromMilliseconds(50);

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(new HangingHandler(), options).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.ProviderUnavailable, exception.Reason);
        Assert.Contains("tempo", exception.Message);
    }

    [Fact]
    public async Task AnalyzeAsync_WhenTheCallerCancels_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Analyzer(new HangingHandler()).AnalyzeAsync(Request(), cancellation.Token));
    }

    [Fact]
    public async Task AnalyzeAsync_TruncatesLongTextsUsingMaxInputCharacters()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse(AnalysisJson)));
        var options = Options();
        options.MaxInputCharacters = 25;

        var result = await Analyzer(handler, options).AnalyzeAsync(Request(), CancellationToken.None);

        Assert.True(result.InputTruncated);
        Assert.Contains("texto foi truncado", handler.Bodies[0]);
        Assert.DoesNotContain("--- Página 2 ---", handler.Bodies[0]);
    }

    [Fact]
    public async Task AnalyzeAsync_WithoutText_FailsBeforeCallingTheProvider()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse(AnalysisJson)));
        var request = new NoteAnalysisRequest("2026.001", "1.00", "NFE", null, new PdfText([new PdfPage(1, "")]));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(request, CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.UnusableInput, exception.Reason);
        Assert.Empty(handler.Requests);
    }

    // Revisão da T-302: sem Retry-After, o atraso vem de error.details[] (google.rpc.RetryInfo)
    [Theory]
    [InlineData("17s", 17_000)]
    [InlineData("1.5s", 1_500)]
    public async Task AnalyzeAsync_With429WithoutHeader_ReadsTheRetryDelayFromRetryInfo(string retryDelay, int expectedMilliseconds)
    {
        var body = $$"""
            { "error": { "code": 429, "message": "Quota exceeded", "status": "RESOURCE_EXHAUSTED",
              "details": [
                { "@type": "type.googleapis.com/google.rpc.QuotaFailure", "violations": [] },
                { "@type": "type.googleapis.com/google.rpc.RetryInfo", "retryDelay": "{{retryDelay}}" }
              ] } }
            """;
        var handler = new FakeHandler(_ => Json(HttpStatusCode.TooManyRequests, body));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.RateLimited, exception.Reason);
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), exception.RetryAfter);
    }

    [Fact]
    public async Task AnalyzeAsync_With429WithoutAnyDelay_LeavesRetryAfterEmpty()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.TooManyRequests, "{}"));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Null(exception.RetryAfter);
    }

    [Fact]
    public async Task AnalyzeAsync_With408_ThrowsTransientProviderUnavailable()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.RequestTimeout, "{}"));

        var exception = await Assert.ThrowsAsync<AnalysisFailedException>(() => Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None));

        Assert.Equal(AnalysisFailureReason.ProviderUnavailable, exception.Reason);
        Assert.True(exception.IsTransient);
        Assert.Contains("408", exception.Message);
    }

    [Fact]
    public async Task AnalyzeAsync_SendsThePdfTextBetweenTheDelimiters()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, GeminiResponse(AnalysisJson)));

        await Analyzer(handler).AnalyzeAsync(Request(), CancellationToken.None);

        using var body = JsonDocument.Parse(handler.Bodies[0]);
        var userText = body.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString()!;
        var start = userText.IndexOf(NoteAnalysisPrompt.TextStartDelimiter, StringComparison.Ordinal);
        var end = userText.IndexOf(NoteAnalysisPrompt.TextEndDelimiter, StringComparison.Ordinal);
        var page = userText.IndexOf("Texto da página um.", StringComparison.Ordinal);
        Assert.True(start >= 0 && start < page && page < end);
    }

    [Fact]
    public void Constructor_WithoutApiKey_Throws()
    {
        var options = Options();
        options.ApiKey = " ";

        Assert.Throws<InvalidOperationException>(() => Analyzer(new FakeHandler(_ => Json(HttpStatusCode.OK, "{}")), options));
    }
}
