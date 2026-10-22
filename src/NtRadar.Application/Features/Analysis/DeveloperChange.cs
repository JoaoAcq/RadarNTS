namespace NtRadar.Application.Features.Analysis;

// Mudança técnica pontual; Element é o nome do campo/grupo/regra/serviço quando a NT o cita (ex.: vTotTrib, Regra 123)
public sealed record DeveloperChange(DeveloperChangeKind Kind, string? Element, string Description);
