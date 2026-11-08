using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.PersonalTracking;

// Define o estado de acompanhamento de uma NT para um usuário. O UserId vai explícito no comando: as ilhas interativas
// da Web o tiram do estado de autenticação do circuito (o escopo de DI por ação não tem usuário confiável)
public sealed record SetTrackingStatusCommand(Guid UserId, Guid TechnicalNoteId, TrackingStatus Status);
