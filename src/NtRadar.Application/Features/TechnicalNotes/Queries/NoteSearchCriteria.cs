using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Critérios já normalizados pela TechnicalNoteQueryService para o INoteReadRepository:
// Text sem espaços nas pontas e em minúsculas (ou nulo); CategoryCodes em maiúsculas (vazio = todas);
// Impact e AnalysisStatus valem para a versão mais recente da NT (Impact da análise vigente dela);
// TrackingStatus só com UserId (NT sem acompanhamento conta como NotStarted); Skip/Take já calculados da página
public sealed record NoteSearchCriteria(
    string? Text,
    IReadOnlyList<string> CategoryCodes,
    ImpactLevel? Impact,
    AnalysisStatus? AnalysisStatus,
    TrackingStatus? TrackingStatus,
    Guid? UserId,
    TechnicalNoteOrder Order,
    int Skip,
    int Take);
