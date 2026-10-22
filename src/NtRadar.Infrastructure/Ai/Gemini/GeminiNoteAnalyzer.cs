using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using NtRadar.Application.Features.Analysis;

namespace NtRadar.Infrastructure.Ai.Gemini;

// Provedor Google Gemini (D-01) via REST generateContent, com saída JSON (responseMimeType + responseSchema).
// Só transporta: o prompt vem de NoteAnalysisPrompt e a validação da resposta de NoteAnalysisResponseParser (Application).
// A chave vai no cabeçalho x-goog-api-key, nunca na URL (a URL aparece em logs de HttpClient e de proxies).
// Sem retry automático: 429 e 5xx viram AnalysisFailedException transitória e quem chama decide quando tentar de novo
// (a camada gratuita tem limite por minuto e por dia; insistir na hora só gasta a cota).
public sealed class GeminiNoteAnalyzer : INoteAnalyzer
{
    private const string ApiKeyHeader = "x-goog-api-key";

    private const int MaxErrorDetailLength = 300;

    // finishReason que indicam bloqueio por política, não erro de formato
    private static readonly HashSet<string> BlockedFinishReasons = new(StringComparer.Ordinal)
    {
        "SAFETY", "RECITATION", "BLOCKLIST", "PROHIBITED_CONTENT", "SPII", "LANGUAGE",
    };

    private readonly HttpClient _httpClient;
    private readonly NoteAnalyzerOptions _options;
    private readonly string _apiKey;

    public GeminiNoteAnalyzer(HttpClient httpClient, IOptions<NoteAnalyzerOptions> options)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);

        _httpClient = httpClient;
        _options = options.Value;
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            // O registro em DI usa UnconfiguredNoteAnalyzer quando falta a chave; isto só protege o uso direto
            throw new InvalidOperationException("GeminiNoteAnalyzer exige NoteAnalyzer:ApiKey configurada.");
        }

        _apiKey = _options.ApiKey.Trim();
        Model = NormalizeModel(_options.Model);
    }

    // Nome do modelo sem o prefixo "models/"
    public string Model { get; }

    public TimeSpan Timeout => _httpClient.Timeout;

    public async Task<NoteAnalysisResult> AnalyzeAsync(NoteAnalysisRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Falha de entrada (PDF sem texto) acontece antes de qualquer chamada ao provedor
        var prompt = NoteAnalysisPrompt.Create(request, _options.MaxInputCharacters);

        using var message = new HttpRequestMessage(HttpMethod.Post, GenerateContentUri())
        {
            Content = new StringContent(BuildBody(prompt).ToJsonString(), Encoding.UTF8, "application/json"),
        };
        message.Headers.Add(ApiKeyHeader, _apiKey);

        string body;
        HttpStatusCode status;
        RetryConditionHeaderValue? retryAfter;
        try
        {
            using var response = await _httpClient.SendAsync(message, cancellationToken);
            status = response.StatusCode;
            retryAfter = response.Headers.RetryAfter;
            body = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Cancelamento sem pedido do chamador = Timeout do HttpClient
            throw new AnalysisFailedException(
                $"O Gemini não respondeu dentro do tempo limite de {_httpClient.Timeout} (NoteAnalyzer:Timeout).",
                AnalysisFailureReason.ProviderUnavailable,
                exception);
        }
        catch (HttpRequestException exception)
        {
            throw new AnalysisFailedException(
                $"Falha de rede ao chamar o Gemini: {exception.Message}",
                AnalysisFailureReason.ProviderUnavailable,
                exception);
        }

        if (status != HttpStatusCode.OK)
        {
            throw HttpFailure(status, body, retryAfter);
        }

        var text = ReadCandidateText(body, out var modelVersion);
        var parsed = NoteAnalysisResponseParser.Parse(text);

        return new NoteAnalysisResult(
            parsed.Content,
            string.IsNullOrWhiteSpace(modelVersion) ? Model : modelVersion,
            parsed.Json,
            parsed.Issues,
            prompt.IsTruncated);
    }

    private Uri GenerateContentUri()
    {
        return new Uri(_options.Endpoint, $"models/{Uri.EscapeDataString(Model)}:generateContent");
    }

    private JsonObject BuildBody(NoteAnalysisPrompt prompt)
    {
        return new JsonObject
        {
            ["systemInstruction"] = new JsonObject
            {
                ["parts"] = new JsonArray(new JsonObject { ["text"] = prompt.SystemInstruction }),
            },
            ["contents"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray(new JsonObject { ["text"] = prompt.UserMessage }),
            }),
            ["generationConfig"] = new JsonObject
            {
                ["temperature"] = _options.Temperature,
                ["responseMimeType"] = "application/json",
                ["responseSchema"] = GeminiResponseSchema.Create(),
            },
        };
    }

    private AnalysisFailedException HttpFailure(HttpStatusCode status, string body, RetryConditionHeaderValue? retryAfter)
    {
        var code = ((int)status).ToString(CultureInfo.InvariantCulture);
        var detail = ErrorDetail(body);

        if (status == HttpStatusCode.TooManyRequests)
        {
            return new AnalysisFailedException(
                $"O Gemini recusou por limite de uso (HTTP 429; a camada gratuita tem limite de requisições por minuto e por dia){detail}. Tente de novo mais tarde.",
                AnalysisFailureReason.RateLimited,
                retryAfter: RetryDelay(retryAfter) ?? RetryInfoDelay(body));
        }

        // 408 (o servidor desistiu de esperar a requisição) e 5xx são transitórios
        if (status == HttpStatusCode.RequestTimeout || (int)status >= 500)
        {
            return new AnalysisFailedException(
                $"O Gemini está indisponível (HTTP {code}){detail}.",
                AnalysisFailureReason.ProviderUnavailable,
                retryAfter: RetryDelay(retryAfter));
        }

        return new AnalysisFailedException(
            $"O Gemini recusou a requisição (HTTP {code}) para o modelo {Model}{detail}. Verifique NoteAnalyzer:ApiKey e NoteAnalyzer:Model.",
            AnalysisFailureReason.ProviderRejected);
    }

    // Extrai o texto da resposta: candidates[0].content.parts[*].text (sem as partes de "pensamento")
    private static string ReadCandidateText(string body, out string? modelVersion)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException exception)
        {
            throw new AnalysisFailedException("A resposta do Gemini não é JSON.", AnalysisFailureReason.InvalidOutput, exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new AnalysisFailedException("A resposta do Gemini não é um objeto JSON.", AnalysisFailureReason.InvalidOutput);
            }

            modelVersion = root.TryGetProperty("modelVersion", out var version) && version.ValueKind == JsonValueKind.String
                ? version.GetString()
                : null;

            if (root.TryGetProperty("promptFeedback", out var feedback)
                && feedback.ValueKind == JsonValueKind.Object
                && feedback.TryGetProperty("blockReason", out var blockReason))
            {
                throw new AnalysisFailedException(
                    $"O Gemini bloqueou o prompt (blockReason {blockReason}).",
                    AnalysisFailureReason.ContentBlocked);
            }

            if (!root.TryGetProperty("candidates", out var candidates)
                || candidates.ValueKind != JsonValueKind.Array
                || candidates.GetArrayLength() == 0)
            {
                throw new AnalysisFailedException("O Gemini devolveu uma resposta sem candidatos.", AnalysisFailureReason.InvalidOutput);
            }

            var candidate = candidates[0];
            var finishReason = candidate.TryGetProperty("finishReason", out var reason) && reason.ValueKind == JsonValueKind.String
                ? reason.GetString() ?? string.Empty
                : string.Empty;

            if (BlockedFinishReasons.Contains(finishReason))
            {
                throw new AnalysisFailedException(
                    $"O Gemini bloqueou a resposta (finishReason {finishReason}).",
                    AnalysisFailureReason.ContentBlocked);
            }

            if (finishReason == "MAX_TOKENS")
            {
                throw new AnalysisFailedException(
                    "A resposta do Gemini foi cortada pelo limite de tokens de saída (finishReason MAX_TOKENS); o JSON ficou incompleto.",
                    AnalysisFailureReason.InvalidOutput);
            }

            var text = new StringBuilder();
            if (candidate.TryGetProperty("content", out var content)
                && content.ValueKind == JsonValueKind.Object
                && content.TryGetProperty("parts", out var parts)
                && parts.ValueKind == JsonValueKind.Array)
            {
                foreach (var part in parts.EnumerateArray())
                {
                    var isThought = part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True;
                    if (!isThought && part.TryGetProperty("text", out var partText) && partText.ValueKind == JsonValueKind.String)
                    {
                        text.Append(partText.GetString());
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(text.ToString()))
            {
                var suffix = finishReason.Length == 0 ? string.Empty : $" (finishReason {finishReason})";
                throw new AnalysisFailedException($"O Gemini devolveu um candidato sem texto{suffix}.", AnalysisFailureReason.InvalidOutput);
            }

            return text.ToString();
        }
    }

    // Mensagem de erro do corpo ({"error":{"message":...}}), curta; o Gemini não ecoa a chave nessas mensagens
    private static string ErrorDetail(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("message", out var message)
                && message.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(message.GetString()))
            {
                var text = message.GetString()!.Trim();
                return ": " + (text.Length > MaxErrorDetailLength ? text[..MaxErrorDetailLength] + "…" : text);
            }
        }
        catch (JsonException)
        {
            // Corpo de erro que não é JSON: fica só o código HTTP
        }

        return string.Empty;
    }

    private static TimeSpan? RetryDelay(RetryConditionHeaderValue? retryAfter)
    {
        if (retryAfter?.Delta is { } delta)
        {
            return delta;
        }

        if (retryAfter?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }

        return null;
    }

    // Sem Retry-After, o Gemini informa a espera em error.details[] no formato google.rpc.RetryInfo ("retryDelay": "17s")
    private static TimeSpan? RetryInfoDelay(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("error", out var error)
                || error.ValueKind != JsonValueKind.Object
                || !error.TryGetProperty("details", out var details)
                || details.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var detail in details.EnumerateArray())
            {
                if (detail.ValueKind == JsonValueKind.Object
                    && detail.TryGetProperty("@type", out var type)
                    && type.ValueKind == JsonValueKind.String
                    && type.GetString()!.EndsWith("google.rpc.RetryInfo", StringComparison.Ordinal)
                    && detail.TryGetProperty("retryDelay", out var delay)
                    && delay.ValueKind == JsonValueKind.String
                    && ParseDuration(delay.GetString()!) is { } parsed)
                {
                    return parsed;
                }
            }
        }
        catch (JsonException)
        {
            // Corpo de erro que não é JSON: sem sugestão de espera
        }

        return null;
    }

    // Duração do protobuf em JSON: segundos com fração opcional e sufixo "s" (ex.: "17s", "1.5s")
    private static TimeSpan? ParseDuration(string value)
    {
        var text = value.Trim();
        if (!text.EndsWith('s')
            || !decimal.TryParse(text[..^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)
            || seconds < 0
            || seconds > 86_400)
        {
            return null;
        }

        return TimeSpan.FromMilliseconds((double)(seconds * 1000m));
    }

    private static string NormalizeModel(string? model)
    {
        var name = string.IsNullOrWhiteSpace(model) ? NoteAnalyzerOptions.DefaultModel : model.Trim();
        return name.StartsWith("models/", StringComparison.Ordinal) ? name["models/".Length..] : name;
    }
}
