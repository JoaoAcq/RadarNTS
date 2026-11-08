using NtRadar.Domain.Enums;

namespace NtRadar.Web.Components.Notes;

// Valores confirmados no MilestoneCorrectionDialog (já validados: data preenchida, descrição sem espaços nas pontas)
public sealed record MilestoneCorrectionInput(DateOnly Date, MilestoneType Type, string Description);
