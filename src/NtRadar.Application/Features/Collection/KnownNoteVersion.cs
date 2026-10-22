namespace NtRadar.Application.Features.Collection;

// Retrato de uma versão de NT já gravada, usado pelo detector de versões novas (T-204) e pela coleta (T-205)
// Version nula é um valor de versão válido; Sha256 é nulo quando a versão foi gravada sem o hash do PDF
// PdfUrl e PublishedOn são os da última coleta: o PDF só é baixado de novo quando um deles muda
// (ou na varredura completa diária); TechnicalNoteId e NoteVersionId localizam as entidades para gravar
public sealed record KnownNoteVersion(
    string CategoryCode,
    string Number,
    string? Version,
    string? Sha256,
    Uri PdfUrl,
    DateOnly PublishedOn,
    Guid TechnicalNoteId,
    Guid NoteVersionId);
