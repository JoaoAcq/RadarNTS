using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Acompanhamento de uma NT por um usuário e as anotações dele (sem rastreamento), das mais novas para as mais antigas
public sealed record TrackingData(Tracking Tracking, IReadOnlyList<Annotation> Annotations);
