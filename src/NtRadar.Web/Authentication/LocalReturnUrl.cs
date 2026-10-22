namespace NtRadar.Web.Authentication;

// Proteção contra open redirect nos fluxos de conta (login, cadastro, logout)
// Aceita só caminhos locais ("/..."), como o Url.IsLocalUrl do ASP.NET Core; qualquer outro valor vira a home
public static class LocalReturnUrl
{
    public const string Home = "/";

    public static string Normalize(string? url) => IsLocal(url) ? url! : Home;

    public static bool IsLocal(string? url)
    {
        if (string.IsNullOrEmpty(url) || url[0] != '/')
        {
            return false;
        }

        // "//host" e "/\host" são interpretados pelo navegador como URL de outro host
        if (url.Length > 1 && (url[1] == '/' || url[1] == '\\'))
        {
            return false;
        }

        // Caracteres de controle (quebra de linha, tab) não têm uso legítimo e abrem brecha para injeção de cabeçalho
        return !url.Any(char.IsControl);
    }
}
