namespace NtRadar.Application.Features.PersonalTracking;

// Adiciona uma anotação privada do usuário a uma NT. UserId explícito, como no SetTrackingStatusCommand (T-501)
public sealed record AddAnnotationCommand(Guid UserId, Guid TechnicalNoteId, string Text);
