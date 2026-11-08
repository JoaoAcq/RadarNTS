namespace NtRadar.Application.Features.Maintenance;

// Resultado da limpeza de NTs não vigentes (T-206)
public sealed record NonCurrentNotesCleanupSummary(bool DryRun, IReadOnlyList<CategoryCleanupResult> Categories)
{
    public int TotalCandidates => Categories.Sum(category => category.Candidates.Count);

    public int TotalDeleted => Categories.Sum(category => category.Deleted);

    // Alguma categoria foi ignorada ou alguma remoção falhou: o resultado não é uma conclusão limpa
    public bool HasProblems => Categories.Any(category => category.Skipped || category.Failed > 0 || category.SkippedNotes.Count > 0);
}

// Por categoria: CurrentCount = NTs vigentes na listagem do portal; Candidates = números gravados que não são
// vigentes (nem exemplos "EX "); Deleted = NTs apagadas (0 em dry run); Failed = NTs cuja remoção falhou;
// SkippedReason preenchido quando a categoria foi ignorada (coleta falhou, listagem vazia ou parcial, limite de remoções
// excedido, NTs com dados de usuários sem --force), sem nenhuma remoção; Candidates traz as candidatas quando já calculadas
public sealed record CategoryCleanupResult(
    string CategoryCode,
    string SourceName,
    int CurrentCount,
    IReadOnlyList<string> Candidates,
    int Deleted,
    int Failed,
    string? SkippedReason,
    IReadOnlyList<string>? SkippedNotesOrNull = null)
{
    // NTs ignoradas uma a uma (ex.: dados de usuários surgiram depois da listagem), com o motivo
    public IReadOnlyList<string> SkippedNotes => SkippedNotesOrNull ?? [];

    public bool Skipped => SkippedReason is not null;
}
