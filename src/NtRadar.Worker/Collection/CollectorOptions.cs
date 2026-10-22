using NtRadar.Application.Features.Collection;

namespace NtRadar.Worker.Collection;

// Configuração da coleta (seção "Collector"); TimeSpan no formato "hh:mm:ss" (ex.: "06:00:00")
public sealed class CollectorOptions
{
    public const string SectionName = "Collector";

    // Liga a coleta. Sem valor configurado, fica ligada só quando há ConnectionStrings:Default
    // (smoke tests da Web e dev sem banco não coletam); resolvido no AddWorker
    public bool? Enabled { get; set; }

    // Intervalo entre execuções (D-07: a cada 6 horas)
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(6);

    // Espera antes da primeira execução depois que o host sobe (reinícios seguidos não disparam coletas em sequência)
    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromMinutes(2);

    // Periodicidade da varredura completa (baixa o PDF de todas as versões conhecidas; D-07: diária)
    public TimeSpan FullSweepInterval { get; set; } = TimeSpan.FromHours(24);

    // Tempo máximo para um scraper devolver a listagem
    public TimeSpan SourceTimeout { get; set; } = CollectionRunOptions.DefaultSourceTimeout;

    // Tempo máximo para baixar um PDF
    public TimeSpan PdfTimeout { get; set; } = CollectionRunOptions.DefaultPdfTimeout;
}
