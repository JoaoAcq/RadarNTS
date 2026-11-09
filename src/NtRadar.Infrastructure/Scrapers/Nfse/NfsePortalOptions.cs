namespace NtRadar.Infrastructure.Scrapers.Nfse;

// Opções do scraper da NFS-e Nacional (seção "Scrapers:Nfse").
public sealed class NfsePortalOptions
{
    public const string SectionName = "Scrapers:Nfse";

    public const int DefaultMinimumYear = 2024;

    // Pastas do portal gov.br (Plone) lidas pela visão folder_summary_view
    public static readonly IReadOnlyList<string> DefaultFolders =
    [
        "https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/rtc/folder_summary_view",
        "https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/producao-restrita/folder_summary_view",
        "https://www.gov.br/nfse/pt-br/nfs-e-via/documentacao-tecnica/notas-tecnicas/folder_summary_view",
    ];

    // Só NTs com data de publicação neste ano ou depois são coletadas.
    public int MinimumYear { get; set; } = DefaultMinimumYear;

    // Vazio = usa DefaultFolders (o binder de configuração acrescenta a arrays com valor padrão, por isso o padrão não fica aqui)
    public string[] Folders { get; set; } = [];

    public IReadOnlyList<Uri> GetFolderUrls()
    {
        IEnumerable<string> source = Folders.Length > 0 ? Folders : DefaultFolders;
        return source.Select(Parse).ToList();
    }

    private static Uri Parse(string value)
    {
        if (Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            return uri;
        }

        throw new InvalidOperationException($"URL de pasta inválida em {SectionName}:Folders: '{value}'.");
    }
}
