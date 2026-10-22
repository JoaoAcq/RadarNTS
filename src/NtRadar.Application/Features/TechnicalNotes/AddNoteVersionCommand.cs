namespace NtRadar.Application.Features.TechnicalNotes;

// Nova versão de uma NT existente; PdfUrl em texto (vem de formulário) e Version opcional
public sealed record AddNoteVersionCommand(
    Guid TechnicalNoteId,
    string? Version,
    DateOnly PublishedOn,
    string PdfUrl);
