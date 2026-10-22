namespace NtRadar.Application.Common;

// Gravação recusada porque o registro já existe (violação de unicidade no banco, ex.: duas abas cadastrando a mesma NT),
// porque o dado mudou desde que a tela o leu (T-304: marco já promovido, análise substituída por reanálise) ou porque
// outra operação gravou a mesma linha no meio (T-305: concorrência otimista pelo xmin); Reason distingue os casos.
// A camada de apresentação mostra a mensagem ao usuário
public sealed class ConflictException : Exception
{
    public ConflictException(string message, ConflictReason reason = ConflictReason.Duplicate)
        : base(message)
    {
        Reason = reason;
    }

    public ConflictException(string message, Exception innerException, ConflictReason reason = ConflictReason.Duplicate)
        : base(message, innerException)
    {
        Reason = reason;
    }

    public ConflictReason Reason { get; }
}
