namespace NtRadar.Application.Features.Collection;

// PDF baixado de um portal, já validado pela assinatura "%PDF-"
// Sha256 é o hash do conteúdo em hexadecimal minúsculo; ContentType é o informado pelo servidor (pode faltar)
public sealed record DownloadedPdf(Uri Uri, byte[] Content, string Sha256, string? ContentType)
{
    // Cria o registro calculando o hash a partir do conteúdo, para que hash e bytes nunca divirjam
    public static DownloadedPdf FromContent(Uri uri, byte[] content, string? contentType)
    {
        return new DownloadedPdf(uri, content, PdfHash.Compute(content), contentType);
    }
}
