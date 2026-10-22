namespace NtRadar.Application.Features.Analysis;

// Contrato de extração do texto de um PDF, página a página (D-03: implementado com PdfPig na Infrastructure)
// Lança InvalidDataException quando o conteúdo não é um PDF, está corrompido ou passa do limite de páginas;
// EncryptedPdfException quando o PDF exige senha para abrir; o cancelamento segue como OperationCanceledException.
// Um PDF sem camada de texto (digitalizado) não é erro: devolve as páginas com texto vazio (PdfText.HasText = false)
public interface IPdfTextExtractor
{
    Task<PdfText> ExtractAsync(byte[] pdf, CancellationToken cancellationToken);
}
