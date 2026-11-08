using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Versão no seletor e no histórico da aba Documentação
public sealed record NoteVersionSummaryDto(Guid Id, string? Version, DateOnly PublishedOn, AnalysisStatus AnalysisStatus, bool IsLatest);
