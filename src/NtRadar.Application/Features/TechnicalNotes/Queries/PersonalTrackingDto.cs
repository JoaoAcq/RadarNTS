using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Acompanhamento do usuário no Detalhe. IsTracked = false: o usuário ainda não acompanha a NT (Status NotStarted e
// nenhuma anotação). Anotações das mais novas para as mais antigas
public sealed record PersonalTrackingDto(TrackingStatus Status, bool IsTracked, IReadOnlyList<AnnotationDto> Annotations);
