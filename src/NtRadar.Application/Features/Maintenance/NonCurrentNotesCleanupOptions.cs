namespace NtRadar.Application.Features.Maintenance;

// Opções da limpeza (T-206): MaxDeletions = máximo de NTs candidatas por categoria (acima disso a categoria é ignorada);
// Force = permite apagar NTs que têm acompanhamentos ou anotações de usuários. Force não contorna listagem parcial nem o limite
public sealed record NonCurrentNotesCleanupOptions(int MaxDeletions = NonCurrentNotesCleanupOptions.DefaultMaxDeletions, bool Force = false)
{
    public const int DefaultMaxDeletions = 20;
}
