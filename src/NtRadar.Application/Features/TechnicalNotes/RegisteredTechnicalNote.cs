namespace NtRadar.Application.Features.TechnicalNotes;

// Ids gerados pelo cadastro manual da NT e da sua primeira versão
public sealed record RegisteredTechnicalNote(Guid TechnicalNoteId, Guid NoteVersionId);
