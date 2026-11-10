namespace NtRadar.Infrastructure.Scrapers.Nfe;

// Opções do scraper do NF-e/NFC-e (seção "Scrapers:Nfe").
public sealed class NfePortalOptions
{
    public const string SectionName = "Scrapers:Nfe";

    public const int DefaultMinimumYear = 2024;

    // O portal lista as NTs desde 2007. Só as publicações (versões) com data de publicação neste ano ou depois são
    // coletadas, o mesmo corte do CT-e, MDF-e e NFS-e: uma NT antiga com versão nova publicada depois do corte continua
    public int MinimumYear { get; set; } = DefaultMinimumYear;
}
