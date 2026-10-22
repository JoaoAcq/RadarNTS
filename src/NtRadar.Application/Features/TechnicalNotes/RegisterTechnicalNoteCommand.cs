namespace NtRadar.Application.Features.TechnicalNotes;

// Cadastro manual de uma NT com a primeira versão; PdfUrl em texto (vem de formulário) e Version opcional
public sealed record RegisterTechnicalNoteCommand(
    string CategoryCode,
    string Number,
    string Title,
    string? Version,
    DateOnly PublishedOn,
    string PdfUrl);
