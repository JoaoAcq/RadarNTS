using System.Text;

namespace NtRadar.Infrastructure.Persistence;

// Converte nomes PascalCase do C# para snake_case do PostgreSQL (ex.: PdfSha256 -> pdf_sha256)
internal static class SnakeCaseNaming
{
    public static string ToSnakeCase(string name)
    {
        StringBuilder builder = new(name.Length + 8);

        for (int i = 0; i < name.Length; i++)
        {
            char current = name[i];

            if (char.IsUpper(current))
            {
                // Underscore antes de uma maiúscula que inicia palavra (após minúscula/dígito, ou fim de sigla: "PDFUrl" -> pdf_url)
                bool previousIsLowerOrDigit = i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]));
                bool endsAcronym = i > 0 && char.IsUpper(name[i - 1]) && i + 1 < name.Length && char.IsLower(name[i + 1]);

                if (previousIsLowerOrDigit || endsAcronym)
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(current));
            }
            else
            {
                builder.Append(current);
            }
        }

        return builder.ToString();
    }
}
