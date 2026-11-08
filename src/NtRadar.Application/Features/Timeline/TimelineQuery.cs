using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.Timeline;

// Filtros do Cronograma (T-405). Categorias: CategoryCodes informado vale; senão, com UserId e preferências no Perfil,
// as categorias do Perfil; senão todas. IncludeAllCategories ignora as preferências (opção "todas" na tela)
public sealed record TimelineQuery
{
    public IReadOnlyCollection<string>? CategoryCodes { get; init; }

    public bool IncludeAllCategories { get; init; }

    public MilestoneType? Type { get; init; }

    public TimelinePeriod Period { get; init; } = TimelinePeriod.Upcoming;

    public Guid? UserId { get; init; }
}
