using System.Security.Cryptography;

namespace NtRadar.Application.Features.Collection;

// Hash SHA-256 do conteúdo do PDF: identifica a versão publicada (T-204 compara número + versão + hash)
public static class PdfHash
{
    // Devolve o SHA-256 em hexadecimal minúsculo (64 caracteres)
    public static string Compute(ReadOnlySpan<byte> content)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(content, hash);
        return Convert.ToHexStringLower(hash);
    }
}
