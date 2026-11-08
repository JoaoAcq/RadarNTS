namespace NtRadar.Application.Common;

// Página de uma consulta: Page começa em 1; TotalCount é o total filtrado (para "Mostrando 20 de 462")
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasMore => Page < TotalPages;
}
