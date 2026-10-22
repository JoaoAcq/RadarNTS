using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.Analysis;

// Conteúdo da análise já validado, na forma que as abas do Detalhe exibem:
// resumo executivo (Headline, Summary "em poucas palavras", Objective, Impact, KeyPoints, Milestones),
// análise para desenvolvedores (DeveloperAnalysis) e documentação (Documentation)
public sealed record NoteAnalysisContent(
    string Headline,
    string Summary,
    string Objective,
    ImpactLevel Impact,
    string? ImpactRationale,
    IReadOnlyList<string> KeyPoints,
    IReadOnlyList<AnalyzedMilestone> Milestones,
    DeveloperAnalysis DeveloperAnalysis,
    IReadOnlyList<DocumentationReference> Documentation)
{
    // Marcos da IA cujo trecho de origem não foi achado no PDF (preenchido pela análise, T-303; vazio na saída do parser)
    public IReadOnlyList<UnverifiedMilestone> UnverifiedMilestones { get; init; } = [];
}
