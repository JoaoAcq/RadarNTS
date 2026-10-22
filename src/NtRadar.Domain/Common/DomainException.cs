namespace NtRadar.Domain.Common;

// Violação de uma regra ou invariante do domínio
public sealed class DomainException : Exception
{
    public DomainException(string message)
        : base(message)
    {
    }
}
