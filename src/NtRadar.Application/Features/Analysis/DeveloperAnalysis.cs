namespace NtRadar.Application.Features.Analysis;

// Análise para desenvolvedores em forma estruturada (e não markdown livre):
// a aba do Detalhe agrupa as mudanças por tipo e mostra Element (campo, grupo, regra) em fonte monoespaçada,
// sem precisar renderizar markdown vindo da IA (evita HTML arbitrário na página)
public sealed record DeveloperAnalysis(string Overview, IReadOnlyList<DeveloperChange> Changes)
{
    public static DeveloperAnalysis Empty { get; } = new(string.Empty, []);
}
