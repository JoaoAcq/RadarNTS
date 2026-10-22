using NtRadar.Application.Features.Analysis;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Fakes;

// Analisador falso (sem IA real): por número da NT devolve o conteúdo configurado ou lança a exceção configurada;
// sem configuração devolve DefaultContent. Registra cada requisição recebida
internal sealed class FakeNoteAnalyzer : INoteAnalyzer
{
    public const string ModelName = "fake-model-1";

    // Trechos presentes no texto padrão do FakePdfTextExtractor
    public const string HomologationExcerpt = "Ambiente de homologação a partir de 01/09/2026";
    public const string ProductionExcerpt = "Produção a partir de 01/10/2026";

    private readonly Dictionary<string, Func<NoteAnalysisRequest, NoteAnalysisContent>> _contents = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Exception> _failures = new(StringComparer.Ordinal);

    public List<NoteAnalysisRequest> Requests { get; } = [];

    public static NoteAnalysisContent DefaultContent(params AnalyzedMilestone[] milestones)
    {
        return new NoteAnalysisContent(
            "Novo leiaute",
            "Resumo da NT.",
            "Objetivo da NT.",
            ImpactLevel.High,
            "Muda o leiaute.",
            ["Ponto 1"],
            milestones.Length > 0
                ? milestones
                :
                [
                    new AnalyzedMilestone(new DateOnly(2026, 9, 1), MilestoneType.Homologation, "Homologação", HomologationExcerpt),
                    new AnalyzedMilestone(new DateOnly(2026, 10, 1), MilestoneType.Production, "Produção", ProductionExcerpt),
                ],
            new DeveloperAnalysis("Atualizar o leiaute.", [new DeveloperChange(DeveloperChangeKind.Field, "vTotTrib", "Campo novo.")]),
            [new DocumentationReference("Manual", null, new Uri("https://example.com/manual.pdf"))]);
    }

    public void Returns(string noteNumber, NoteAnalysisContent content) => _contents[noteNumber] = _ => content;

    public void Throws(string noteNumber, Exception exception) => _failures[noteNumber] = exception;

    // Executado no início de cada chamada (ex.: cancelar o token no meio da análise)
    public Action? BeforeAnalyze { get; set; }

    public Task<NoteAnalysisResult> AnalyzeAsync(NoteAnalysisRequest request, CancellationToken cancellationToken)
    {
        BeforeAnalyze?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        Requests.Add(request);

        if (_failures.TryGetValue(request.NoteNumber, out Exception? failure))
        {
            throw failure;
        }

        NoteAnalysisContent content = _contents.TryGetValue(request.NoteNumber, out var factory) ? factory(request) : DefaultContent();
        return Task.FromResult(new NoteAnalysisResult(content, ModelName, "{\"raw\":true}", [], InputTruncated: false));
    }
}
