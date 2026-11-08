namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Página devolvida pelo INoteReadRepository: as linhas pedidas (Skip/Take) e o total filtrado
public sealed record NoteSearchPage(IReadOnlyList<NoteListRow> Rows, int TotalCount);
