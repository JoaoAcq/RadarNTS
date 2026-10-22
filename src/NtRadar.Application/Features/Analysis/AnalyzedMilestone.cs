using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.Analysis;

// Marco extraído pela IA; SourceExcerpt é sempre preenchido (requisito do SPEC: todo marco gerado guarda o trecho do PDF)
public sealed record AnalyzedMilestone(DateOnly Date, MilestoneType Type, string Description, string SourceExcerpt);
