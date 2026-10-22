namespace NtRadar.Application.Features.Collection;

// Publicação de Nota Técnica como coletada de um portal, antes de ser persistida
// Version é nula quando o portal não informa a versão; Title corresponde a nota_tecnica.titulo
// CategoryCode (ex.: "NFE") é resolvido contra a entidade Category na gravação (T-205)
// A validação dos valores é responsabilidade de cada scraper
public sealed record CollectedPublication(
    string Number,
    string? Version,
    DateOnly PublishedOn,
    Uri PdfUrl,
    string CategoryCode,
    string Title);
