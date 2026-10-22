namespace NtRadar.Application.Features.Collection;

// Parâmetros de uma execução da coleta
// FullSweep: baixa o PDF de todas as versões conhecidas (varredura completa diária, D-07), para detectar PDF
// republicado sem mudança de URL/data; quem decide quando ela é devida é o chamador (Worker, pelo relógio)
public sealed record CollectionRunOptions(bool FullSweep)
{
    public static readonly TimeSpan DefaultSourceTimeout = TimeSpan.FromMinutes(2);

    public static readonly TimeSpan DefaultPdfTimeout = TimeSpan.FromMinutes(3);

    // Tempo máximo para um scraper devolver a listagem
    public TimeSpan SourceTimeout { get; init; } = DefaultSourceTimeout;

    // Tempo máximo para baixar um PDF
    public TimeSpan PdfTimeout { get; init; } = DefaultPdfTimeout;
}
