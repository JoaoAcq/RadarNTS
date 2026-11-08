namespace NtRadar.Application.Features.TechnicalNotes.Queries;

public sealed record AnnotationDto(Guid Id, string Text, DateTimeOffset CreatedAt);
