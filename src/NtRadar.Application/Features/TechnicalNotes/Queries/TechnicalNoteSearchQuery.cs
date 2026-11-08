using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Busca da tela Notas Técnicas (T-403). Text: parte do número ou do título, sem diferenciar maiúsculas (os acentos
// precisam bater: sem a extensão unaccent no banco). CategoryCodes vazio/nulo = todas. Impact e AnalysisStatus valem
// para a versão mais recente. TrackingStatus só vale com UserId (ignorado sem usuário). Page começa em 1;
// PageSize entre 1 e MaxPageSize (valores fora são ajustados)
public sealed record TechnicalNoteSearchQuery
{
    public const int DefaultPageSize = 20;

    public const int MaxPageSize = 100;

    // Página máxima aceita (valores maiores são ajustados); com MaxPageSize o offset nunca estoura int
    public const int MaxPage = 10_000;

    // Textos maiores são cortados (busca não precisa de mais que isso)
    public const int MaxTextLength = 100;

    public string? Text { get; init; }

    public IReadOnlyCollection<string>? CategoryCodes { get; init; }

    public ImpactLevel? Impact { get; init; }

    public AnalysisStatus? AnalysisStatus { get; init; }

    public TrackingStatus? TrackingStatus { get; init; }

    public Guid? UserId { get; init; }

    public TechnicalNoteOrder Order { get; init; } = TechnicalNoteOrder.Recent;

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = DefaultPageSize;
}
