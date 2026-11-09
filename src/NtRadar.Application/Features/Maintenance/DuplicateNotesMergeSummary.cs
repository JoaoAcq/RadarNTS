namespace NtRadar.Application.Features.Maintenance;

// Resultado da junção de duplicatas (T-703)
public sealed record DuplicateNotesMergeSummary(bool DryRun, IReadOnlyList<CategoryMergeResult> Categories)
{
    public int TotalCanonicalized => Categories.Sum(category => category.Canonicalized);

    public int TotalMergedVersions => Categories.Sum(category => category.MergedVersions);

    public int TotalDeletedNotes => Categories.Sum(category => category.DeletedNotes);

    // Alguma categoria foi ignorada, alguma junção foi ignorada ou falhou: o resultado não é uma conclusão limpa
    public bool HasProblems => Categories.Any(category => category.Skipped || category.Failed > 0 || category.SkippedMerges.Count > 0);
}

// Por categoria. Planned*: o que o planejamento encontrou (em dry run é só isso); Canonicalized/MergedVersions/DeletedNotes:
// o que foi gravado (0 em dry run); Failed: grupos cuja gravação falhou; SkippedReason: categoria inteira ignorada
// (ex.: limite excedido), sem nenhuma alteração; SkippedMerges: junções ignoradas uma a uma, com o motivo (ex.: marcos
// manuais ou acompanhamentos sem --force); Details: uma linha por item planejado, para conferência
public sealed record CategoryMergeResult(
    string CategoryCode,
    int PlannedCanonicalizations,
    int PlannedMerges,
    int PlannedNoteDeletions,
    int Canonicalized,
    int MergedVersions,
    int DeletedNotes,
    int Failed,
    string? SkippedReason,
    IReadOnlyList<string> SkippedMerges,
    IReadOnlyList<string> Details)
{
    public bool Skipped => SkippedReason is not null;
}
