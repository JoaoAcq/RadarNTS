namespace NtRadar.Application.Features.Maintenance;

// Opções da junção de duplicatas (T-703): MaxMerges = máximo de versões duplicadas a juntar por categoria (acima disso a
// categoria é ignorada); Force = permite juntar quando a duplicata tem marcos manuais ou há acompanhamentos de usuários a juntar
public sealed record DuplicateNotesMergeOptions(int MaxMerges = DuplicateNotesMergeOptions.DefaultMaxMerges, bool Force = false)
{
    public const int DefaultMaxMerges = 20;
}
