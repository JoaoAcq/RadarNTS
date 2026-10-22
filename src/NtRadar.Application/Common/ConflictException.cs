namespace NtRadar.Application.Common;

// Gravação recusada porque o registro já existe (violação de unicidade no banco, ex.: duas abas cadastrando a mesma NT);
// a camada de apresentação mostra a mensagem ao usuário
public sealed class ConflictException : Exception
{
    public ConflictException(string message)
        : base(message)
    {
    }

    public ConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
