using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Linha da busca de NTs (projeção do banco, sem rastreamento): a NT com a sua versão mais recente.
// AnalysisContent é o JSON da análise vigente da versão mais recente (null sem análise); a Application o lê com
// NoteAnalysisContentJson. TrackingStatus é o do usuário informado (null sem usuário ou sem acompanhamento)
public sealed record NoteListRow(
    Guid TechnicalNoteId,
    string Number,
    string Title,
    Guid CategoryId,
    string CategoryCode,
    string CategoryName,
    Guid LatestVersionId,
    string? LatestVersion,
    DateOnly PublishedOn,
    AnalysisStatus AnalysisStatus,
    bool RequiresMilestoneReview,
    ImpactLevel? Impact,
    string? AnalysisContent,
    TrackingStatus? TrackingStatus,
    int VersionCount);
