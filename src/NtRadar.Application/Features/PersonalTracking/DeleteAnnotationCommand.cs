namespace NtRadar.Application.Features.PersonalTracking;

// Apaga uma anotação do próprio usuário
public sealed record DeleteAnnotationCommand(Guid UserId, Guid AnnotationId);
