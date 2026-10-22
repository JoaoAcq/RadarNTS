using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.Analysis;

// Marco devolvido pela IA que não virou Milestone (review da T-303): fica no conteúdo gravado da análise
// (unverifiedMilestones), com o motivo, para revisão humana; nunca entra no Cronograma
public sealed record UnverifiedMilestone(DateOnly Date, MilestoneType Type, string Description, string SourceExcerpt, string Reason);
