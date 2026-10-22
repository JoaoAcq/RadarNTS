namespace NtRadar.Application.Features.Analysis;

// Texto de um PDF, página a página e na ordem do documento.
// O texto por página permite localizar de volta a página de onde saiu o trecho de origem de cada marco (T-303)
public sealed class PdfText
{
    // Separador entre páginas no texto completo: uma linha em branco, igual à de parágrafo
    public const string PageSeparator = "\n\n";

    private readonly PdfPage[] _pages;
    private string? _fullText;
    private CompactIndex? _compactIndex;

    // As páginas devem vir numeradas em sequência a partir de 1 (página sem texto entra com texto vazio)
    public PdfText(IEnumerable<PdfPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);

        _pages = [.. pages];
        for (var index = 0; index < _pages.Length; index++)
        {
            var page = _pages[index] ?? throw new ArgumentException("A lista de páginas contém um item nulo.", nameof(pages));
            ArgumentNullException.ThrowIfNull(page.Text, nameof(pages));

            if (page.Number != index + 1)
            {
                throw new ArgumentException(
                    $"As páginas devem ser numeradas em sequência a partir de 1; posição {index + 1} recebeu a página {page.Number}.",
                    nameof(pages));
            }
        }
    }

    public IReadOnlyList<PdfPage> Pages => _pages;

    public int PageCount => _pages.Length;

    // Falso para PDF sem camada de texto (ex.: digitalizado sem OCR): não há o que mandar para a IA
    public bool HasText => _pages.Any(page => !string.IsNullOrWhiteSpace(page.Text));

    // Texto completo do documento, páginas unidas por PageSeparator (páginas vazias mantêm o separador)
    public string FullText => _fullText ??= string.Join(PageSeparator, _pages.Select(page => page.Text));

    // Página pelo número (a partir de 1)
    public PdfPage GetPage(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, _pages.Length);

        return _pages[number - 1];
    }

    // Número da página onde o trecho começa, ou null se não for encontrado.
    // A comparação (PdfTextNormalizer.SearchKey) ignora diferenças de espaços/quebras de linha, maiúsculas, acentos,
    // formas de compatibilidade (NFKC) e a hifenização de fim de linha, porque a IA costuma devolver o trecho numa linha
    // só e com a palavra inteira; um trecho que atravessa a quebra de página devolve a página onde ele começa
    public int? FindPageNumber(string excerpt)
    {
        ArgumentNullException.ThrowIfNull(excerpt);

        var compactExcerpt = PdfTextNormalizer.SearchKey(excerpt);
        if (compactExcerpt.Length == 0)
        {
            return null;
        }

        var index = _compactIndex ??= BuildCompactIndex();
        var position = index.Text.IndexOf(compactExcerpt, StringComparison.Ordinal);
        if (position < 0)
        {
            return null;
        }

        // Última página não vazia cujo início é menor ou igual à posição encontrada
        for (var page = _pages.Length - 1; page >= 0; page--)
        {
            if (index.HasContent[page] && index.PageStarts[page] <= position)
            {
                return page + 1;
            }
        }

        return null;
    }

    // Texto compacto do documento (páginas não vazias unidas por um espaço) com o deslocamento inicial de cada página;
    // montado uma vez, na primeira busca, e reaproveitado pelas seguintes (T-303 busca um trecho por marco)
    private CompactIndex BuildCompactIndex()
    {
        var pageStarts = new int[_pages.Length];
        var hasContent = new bool[_pages.Length];
        var compactPages = new List<string>(_pages.Length);
        var offset = 0;
        for (var page = 0; page < _pages.Length; page++)
        {
            var compactPage = PdfTextNormalizer.SearchKey(_pages[page].Text);
            if (compactPage.Length > 0 && compactPages.Count > 0)
            {
                offset++; // espaço que separa a página da anterior
            }

            pageStarts[page] = offset;
            hasContent[page] = compactPage.Length > 0;
            if (hasContent[page])
            {
                compactPages.Add(compactPage);
                offset += compactPage.Length;
            }
        }

        return new CompactIndex(string.Join(' ', compactPages), pageStarts, hasContent);
    }

    private sealed record CompactIndex(string Text, int[] PageStarts, bool[] HasContent);
}
