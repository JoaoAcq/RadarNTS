using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Próximo marco vigente da NT (data de hoje em diante, no fuso de Brasília); DaysUntil 0 = hoje
public sealed record NextMilestoneDto(DateOnly Date, MilestoneType Type, string Description, int DaysUntil);
