using System.Text;
using NtRadar.Application.Features.Analysis;

namespace NtRadar.Application.Tests.Fakes;

// Extrator falso: o texto é escolhido pelo conteúdo do PDF (como o FakePdfDownloader.Serve o definiu);
// sem configuração devolve DefaultText, que contém os trechos padrão do FakeNoteAnalyzer
internal sealed class FakePdfTextExtractor : IPdfTextExtractor
{
    private readonly Dictionary<string, PdfText> _texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Exception> _failures = new(StringComparer.Ordinal);

    public static PdfText DefaultText { get; } = new(
    [
        new PdfPage(1, "Nota Técnica\nAmbiente de homologação a partir de 01/09/2026."),
        new PdfPage(2, "Produção a partir de 01/10/2026."),
    ]);

    public int Calls { get; private set; }

    public void Returns(string pdfContent, params string[] pageTexts)
    {
        _texts[pdfContent] = new PdfText(pageTexts.Select((text, index) => new PdfPage(index + 1, text)));
    }

    public void Throws(string pdfContent, Exception exception) => _failures[pdfContent] = exception;

    public Task<PdfText> ExtractAsync(byte[] pdf, CancellationToken cancellationToken)
    {
        Calls++;
        string content = Encoding.ASCII.GetString(pdf);

        if (_failures.TryGetValue(content, out Exception? failure))
        {
            throw failure;
        }

        return Task.FromResult(_texts.TryGetValue(content, out PdfText? text) ? text : DefaultText);
    }
}
