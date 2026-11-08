namespace NtRadar.Infrastructure.Scrapers.Mdfe;

// Opções do scraper do MDF-e (seção "Scrapers:Mdfe").
public sealed class MdfePortalOptions
{
    public const string SectionName = "Scrapers:Mdfe";

    public const int DefaultMinimumYear = 2024;

    // A listagem é por ano: só as seções com ano igual ou maior que este valor são coletadas.
    public int MinimumYear { get; set; } = DefaultMinimumYear;
}
