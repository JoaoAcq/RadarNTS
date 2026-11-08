namespace NtRadar.Infrastructure.Scrapers.Cte;

// Opções do scraper do CT-e (seção "Scrapers:Cte").
public sealed class CtePortalOptions
{
    public const string SectionName = "Scrapers:Cte";

    public const int DefaultMinimumYear = 2024;

    // O portal do CT-e não separa "vigentes": lista por ano desde 2009. Só as seções com ano
    // igual ou maior que este valor são coletadas (equivalente de "vigentes" para o CT-e).
    public int MinimumYear { get; set; } = DefaultMinimumYear;
}
