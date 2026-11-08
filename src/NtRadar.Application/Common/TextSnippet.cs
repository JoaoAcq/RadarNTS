namespace NtRadar.Application.Common;

// Corta textos longos para cards e listas (o CSS ainda limita as linhas); corta no último espaço antes do limite
public static class TextSnippet
{
    public const int DefaultMaxLength = 280;

    public static string? Truncate(string? text, int maxLength = DefaultMaxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string trimmed = text.Trim();
        if (trimmed.Length <= maxLength)
        {
            return trimmed;
        }

        int cut = trimmed.LastIndexOf(' ', maxLength - 1);
        if (cut < maxLength / 2)
        {
            cut = maxLength - 1;
        }

        return string.Concat(trimmed.AsSpan(0, cut).TrimEnd(), "…");
    }
}
