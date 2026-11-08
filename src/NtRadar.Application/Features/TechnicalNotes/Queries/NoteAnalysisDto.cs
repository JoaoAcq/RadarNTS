using NtRadar.Application.Features.Analysis;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Análise vigente da versão selecionada. Content é o conteúdo validado (abas Resumo, Desenvolvedores e Documentação,
// com os marcos não verificados e o PromotedMilestoneId da T-304); null quando o JSON gravado não pôde ser lido
public sealed record NoteAnalysisDto(Guid AnalysisId, string AiModel, DateTimeOffset GeneratedAt, ImpactLevel Impact, NoteAnalysisContent? Content);
