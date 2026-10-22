using System.Text.Json;

namespace NtRadar.Domain.Common;

// Validações reutilizadas pelas entidades; toda falha vira DomainException
internal static class Guard
{
    // Exige texto preenchido e devolve o valor sem espaços nas pontas
    public static string NotBlank(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException($"{fieldName} é obrigatório.");
        }

        return value.Trim();
    }

    // Texto opcional: em branco vira null, senão devolve sem espaços nas pontas
    public static string? OptionalText(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public static Guid NotEmpty(Guid value, string fieldName)
    {
        if (value == Guid.Empty)
        {
            throw new DomainException($"{fieldName} é obrigatório.");
        }

        return value;
    }

    public static DateOnly NotDefault(DateOnly value, string fieldName)
    {
        if (value == default)
        {
            throw new DomainException($"{fieldName} é obrigatório.");
        }

        return value;
    }

    public static DateTimeOffset NotDefault(DateTimeOffset value, string fieldName)
    {
        if (value == default)
        {
            throw new DomainException($"{fieldName} é obrigatório.");
        }

        return value;
    }

    public static TEnum Defined<TEnum>(TEnum value, string fieldName)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new DomainException($"{fieldName} inválido: {value}.");
        }

        return value;
    }

    public static string MaxLength(string value, int maxLength, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new DomainException($"{fieldName} excede o limite de {maxLength} caracteres.");
        }

        return value;
    }

    // URL obrigatória e absoluta (o PDF é baixado a partir dela)
    public static Uri AbsoluteUri(Uri? value, string fieldName)
    {
        if (value is null || !value.IsAbsoluteUri)
        {
            throw new DomainException($"{fieldName} deve ser uma URL absoluta.");
        }

        return value;
    }

    // SHA-256 em hexadecimal: 64 caracteres, normalizado para minúsculas (mesmo formato do PdfHash da Application)
    public static string Sha256(string? value, string fieldName)
    {
        if (value is null || value.Length != 64 || !value.All(char.IsAsciiHexDigit))
        {
            throw new DomainException($"{fieldName} deve ser um SHA-256 em hexadecimal (64 caracteres).");
        }

        return value.ToLowerInvariant();
    }

    // Conteúdo JSON bruto: só confere se é JSON bem formado; a estrutura é responsabilidade da Application
    public static string Json(string? value, string fieldName)
    {
        string content = NotBlank(value, fieldName);

        try
        {
            using JsonDocument _ = JsonDocument.Parse(content);
        }
        catch (JsonException)
        {
            throw new DomainException($"{fieldName} não é um JSON válido.");
        }

        return content;
    }
}
