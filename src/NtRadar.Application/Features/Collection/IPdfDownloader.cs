namespace NtRadar.Application.Features.Collection;

// Contrato de download do PDF de uma Nota Técnica
// Lança HttpRequestException em falha HTTP e InvalidDataException quando o corpo não é um PDF
// (ex.: página de erro ou anti-bot) ou excede o tamanho máximo; TimeoutException quando o download inteiro
// (cabeçalhos + corpo) passa do limite; o cancelamento do chamador segue como OperationCanceledException
public interface IPdfDownloader
{
    Task<DownloadedPdf> DownloadAsync(Uri pdfUrl, CancellationToken cancellationToken);
}
