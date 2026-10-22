using System.Globalization;
using System.Text;

namespace NtRadar.Application.Features.Analysis;

// Normalização do texto extraído do PDF.
// Escolha: dentro de cada linha, qualquer sequência de espaços (tab, NBSP, espaço fino etc.) vira um espaço só e a linha
// é aparada; as quebras de linha são preservadas (datas e prazos das NTs costumam vir em linhas/tabelas próprias e a
// quebra ajuda a IA a separar os marcos); várias linhas em branco seguidas viram uma só (separador de parágrafo);
// caracteres de controle e de formatação invisíveis (zero-width, hífen condicional) são removidos.
// A acentuação é mantida como veio do PDF (sem remoção de diacríticos), já que o trecho de origem é exibido ao usuário.
public static class PdfTextNormalizer
{
    public static string Normalize(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);

        var lines = raw.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var result = new StringBuilder(raw.Length);
        var pendingBlankLine = false;

        foreach (var line in lines)
        {
            var normalizedLine = CollapseWhitespace(line);
            if (normalizedLine.Length == 0)
            {
                // Linha em branco só conta como separador entre linhas com conteúdo
                pendingBlankLine = result.Length > 0;
                continue;
            }

            if (result.Length > 0)
            {
                result.Append(pendingBlankLine ? "\n\n" : "\n");
            }

            result.Append(normalizedLine);
            pendingBlankLine = false;
        }

        return result.ToString();
    }

    // Forma compacta, usada para comparar trechos: todo espaço em branco (inclusive quebras de linha) vira um espaço
    public static string Compact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return CollapseWhitespace(text);
    }

    // Chave de busca do trecho de origem (T-303, revisão da T-301), aplicada igual ao texto do PDF e ao trecho da IA:
    // forma compacta (espaços colapsados, sem invisíveis), NFKC (ligaduras e formas de largura total, como o prompt envia),
    // sem acentos, em minúsculas e sem hífens, juntando a palavra quebrada no fim da linha ("homolo-\ngação" e
    // "homologação" dão a mesma chave; "NF-\ne" e "NF-e" também). Só serve para comparar, nunca para exibir
    public static string SearchKey(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var decomposed = text.Normalize(NormalizationForm.FormKC).Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;
        var afterHyphen = false;

        foreach (var character in decomposed)
        {
            if (char.IsWhiteSpace(character))
            {
                // Espaço/quebra logo depois de um hífen é a quebra de linha da hifenização: a palavra continua
                if (!afterHyphen && builder.Length > 0)
                {
                    pendingSpace = true;
                }

                continue;
            }

            if (IsInvisible(character) || CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (IsHyphen(character))
            {
                afterHyphen = true;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            afterHyphen = false;
            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }

    // Hífen comum e as variantes Unicode de hífen (o hífen condicional já é removido como invisível)
    private static bool IsHyphen(char character)
    {
        return character is '-' or '‐' or '‑';
    }

    // Colapsa espaços em um só, remove caracteres invisíveis e apara as pontas
    private static string CollapseWhitespace(string text)
    {
        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;

        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (IsInvisible(character))
            {
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    // Controle (ex.: \0) e formatação (zero-width space, hífen condicional, BOM) não aparecem no texto lido
    private static bool IsInvisible(char character)
    {
        var category = CharUnicodeInfo.GetUnicodeCategory(character);
        return category is UnicodeCategory.Control or UnicodeCategory.Format;
    }
}
