using System.Text.RegularExpressions;

namespace NtRadar.Domain.Common;

// Forma canônica da versão de uma NT (T-701), usada pelo domínio (NoteVersion.Create), pelos scrapers e pela chave
// do VersionChangeDetector, para que "1.0", "v1.00", "V.1.0" e "1-00" sejam a mesma versão.
//
// Regras: minúsculas; sem prefixo ("v", "v.", "v-", "_v", "versão"); separador "." (aceita "-" e "_" entre as partes);
// sem zeros à esquerda; com duas partes, só o minor zero é completado: "1.0" -> "1.00", "2.0" -> "2.00";
// qualquer outro minor de um dígito é mantido como veio ("1.1" fica "1.1", "1.4" fica "1.4"), sem preenchimento, porque
// é ambíguo: na NF-e o minor anda de dez em dez ("1.1" seria "1.10"), enquanto CT-e e NFS-e contam de um em um
// ("1.1" seria "1.01"). Nunca se adivinha (IsAmbiguous marca esses casos); minors de dois dígitos ("1.10", "1.02") não mudam;
// três ou mais partes ("1.10.1") só perdem os zeros à esquerda de cada parte; sufixo de uma letra é mantido em minúscula
// ("1.02B" -> "1.02b"). Em branco -> null; texto fora do padrão volta aparado e em minúsculas (comportamento anterior).
public static partial class NoteVersionNumber
{
    [GeneratedRegex(
        @"^[_\s]*(?:v(?:ers[aã]o)?[.\-_\s]*)?(?<parts>\d+(?:[.\-_]\d+)+)\s*(?<suffix>[a-z])?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionRegex();

    public static string? Canonicalize(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        string trimmed = version.Trim();
        Match match;
        try
        {
            match = VersionRegex().Match(trimmed);
        }
        catch (RegexMatchTimeoutException)
        {
            return trimmed.ToLowerInvariant();
        }

        if (!match.Success)
        {
            return trimmed.ToLowerInvariant();
        }

        string[] parts = match.Groups["parts"].Value
            .Split(['.', '-', '_'])
            .Select(StripLeadingZeros)
            .ToArray();
        if (parts.Length == 2)
        {
            string[] raw = match.Groups["parts"].Value.Split(['.', '-', '_']);
            if (parts[1] == "0")
            {
                parts[1] = "00";
            }
            else if (raw[1].Length >= 2)
            {
                // "1.01" mantém o zero; só o minor escrito com um dígito (diferente de zero) fica sem preenchimento
                parts[1] = parts[1].PadLeft(2, '0');
            }
        }

        string suffix = match.Groups["suffix"].Success ? match.Groups["suffix"].Value.ToLowerInvariant() : string.Empty;
        return string.Join('.', parts) + suffix;
    }

    // Versão "M.n" com minor de um dígito diferente de zero ("1.1", "v1.4"): não dá para saber se é "1.01" ou "1.10"
    public static bool IsAmbiguous(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return false;
        }

        try
        {
            Match match = VersionRegex().Match(version.Trim());
            if (!match.Success)
            {
                return false;
            }

            string[] raw = match.Groups["parts"].Value.Split(['.', '-', '_']);
            return raw.Length == 2 && raw[1].Length == 1 && raw[1] != "0";
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static string StripLeadingZeros(string digits)
    {
        string stripped = digits.TrimStart('0');
        return stripped.Length == 0 ? "0" : stripped;
    }
}
