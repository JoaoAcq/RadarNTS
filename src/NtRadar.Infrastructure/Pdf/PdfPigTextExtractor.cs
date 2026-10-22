using NtRadar.Application.Features.Analysis;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace NtRadar.Infrastructure.Pdf;

// Extrai o texto do PDF página a página com PdfPig (D-03).
// Usa o ContentOrderTextExtractor: segue a ordem do content stream e insere quebra de linha quando a linha de base
// muda e espaço quando há distância entre letras. Para NTs (texto corrido, títulos e tabelas simples) isso mantém
// as linhas — e as datas — inteiras, ao contrário de page.Text, que concatena letras sem espaços, e sem o custo
// e a imprevisibilidade da segmentação de layout (vizinho mais próximo/docstrum), desnecessária aqui.
// O resultado de cada página passa pelo PdfTextNormalizer (Application)
public sealed class PdfPigTextExtractor : IPdfTextExtractor
{
    // Limite padrão de páginas: as NTs têm de poucas a algumas dezenas de páginas; 300 cobre com folga os anexos
    // e impede que um documento enorme (ou malicioso) prenda o Worker e estoure o contexto da IA
    public const int DefaultMaxPages = 300;

    // A especificação aceita lixo antes do cabeçalho; os leitores procuram "%PDF-" no primeiro 1 KB
    private const int HeaderSearchLength = 1024;

    private static ReadOnlySpan<byte> PdfSignature => "%PDF-"u8;

    private readonly int _maxPages = DefaultMaxPages;

    // Número máximo de páginas aceito; acima disso o PDF é rejeitado com InvalidDataException (não é truncado,
    // para que nenhum marco de uma página ignorada se perca em silêncio)
    public int MaxPages
    {
        get => _maxPages;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxPages = value;
        }
    }

    // A análise do PDF é CPU-bound e síncrona no PdfPig: roda fora da thread do chamador, verificando o
    // cancelamento a cada página
    public Task<PdfText> ExtractAsync(byte[] pdf, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        return Task.Run(() => Extract(pdf, cancellationToken), cancellationToken);
    }

    private PdfText Extract(byte[] pdf, CancellationToken cancellationToken)
    {
        if (!HasPdfHeader(pdf))
        {
            throw new InvalidDataException("O conteúdo não é um PDF (assinatura %PDF- ausente).");
        }

        using var document = ReadPdf(() => PdfDocument.Open(pdf));

        var pageCount = ReadPdf(() => document.NumberOfPages);
        if (pageCount > MaxPages)
        {
            throw new InvalidDataException($"O PDF tem {pageCount} páginas, acima do limite de {MaxPages} páginas.");
        }

        // Só a leitura do PdfPig passa pela conversão de exceções; normalização e montagem do PdfText ficam fora,
        // para que um erro nosso não seja relatado como "PDF corrompido"
        var pages = new List<PdfPage>(pageCount);
        for (var number = 1; number <= pageCount; number++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var pageNumber = number;
            var raw = ReadPdf(() => ContentOrderTextExtractor.GetText(document.GetPage(pageNumber)));
            pages.Add(new PdfPage(number, PdfTextNormalizer.Normalize(raw)));
        }

        return new PdfText(pages);
    }

    // Executa uma chamada ao PdfPig convertendo as falhas dele para o contrato de IPdfTextExtractor, sempre com a
    // exceção original como InnerException: PDF cifrado -> EncryptedPdfException; qualquer outra falha de parsing
    // (xref quebrada, objeto truncado, stream inválido...) -> InvalidDataException; cancelamento e falta de memória seguem
    internal static T ReadPdf<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (PdfDocumentEncryptedException exception)
        {
            throw new EncryptedPdfException("O PDF é protegido por senha de abertura; não é possível extrair o texto sem a senha.", exception);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException($"O PDF está corrompido ou não pôde ser lido: {exception.Message}", exception);
        }
    }

    private static bool HasPdfHeader(byte[] pdf)
    {
        var head = pdf.AsSpan(0, Math.Min(pdf.Length, HeaderSearchLength));
        return head.IndexOf(PdfSignature) >= 0;
    }
}
