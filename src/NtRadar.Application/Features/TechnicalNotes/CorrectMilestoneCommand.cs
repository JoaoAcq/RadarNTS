using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes;

// Correção manual de um marco (Milestone.Correct): preserva o trecho de origem e marca como corrigido
public sealed record CorrectMilestoneCommand(
    Guid MilestoneId,
    DateOnly Date,
    MilestoneType Type,
    string Description);
