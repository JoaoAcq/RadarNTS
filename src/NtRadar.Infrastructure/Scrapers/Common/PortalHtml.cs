using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace NtRadar.Infrastructure.Scrapers.Common;

// Utilidades compartilhadas pelos scrapers da família de portais ASP.NET da Fazenda (NF-e, CT-e, ...).
// Só infraestrutura de HTTP/HTML; nenhuma regra de um portal específico mora aqui.
internal static partial class PortalHtml
{
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WhitespaceRegex();

    // Handler primário com cookies: o portal responde 302 para a mesma URL com
    // AspxAutoDetectCookieSupport=1 e, sem cookies, entra em laço de redirecionamentos
    public static HttpClientHandler CreatePrimaryHandler()
    {
        return new HttpClientHandler
        {
            UseCookies = true,
            CookieContainer = new CookieContainer(),
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            AutomaticDecompression = DecompressionMethods.All,
        };
    }

    // A página declara ISO-8859-1: usa o charset do cabeçalho; sem ele, tenta UTF-8 estrito e cai para Latin-1
    public static string Decode(byte[] bytes, string? charset)
    {
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try
            {
                return Encoding.GetEncoding(charset.Trim('"', ' ')).GetString(bytes);
            }
            catch (ArgumentException)
            {
                // charset desconhecido: segue para a detecção abaixo
            }
        }

        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    // Colapsa espaços e remove espaços nas pontas (\s já cobre o &nbsp; / U+00A0)
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        try
        {
            return WhitespaceRegex().Replace(text, " ").Trim();
        }
        catch (RegexMatchTimeoutException)
        {
            return text.Trim();
        }
    }

    // Lê o texto que vem depois do link, dentro do mesmo parágrafo, até o próximo link (ignora as quebras <br />)
    public static string ReadDescription(IElement anchor)
    {
        var builder = new StringBuilder();
        for (var node = anchor.NextSibling; node is not null; node = node.NextSibling)
        {
            if (node is IElement { LocalName: "a" })
            {
                break;
            }

            builder.Append(' ').Append(node.TextContent);
        }

        return Normalize(builder.ToString());
    }
}
