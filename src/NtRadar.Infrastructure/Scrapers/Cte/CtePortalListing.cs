using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Cte;

// Resultado bruto da leitura da listagem do portal CT-e (só as seções no escopo do ano mínimo).
// EntryCount = itens encontrados; ExcludedByTypeCount = itens de outros DF-e (BP-e, MDF-e; ou CT-e quando lido para o MDF-e), descartados de propósito;
// DuplicateCount = repetições de (número, versão); SkippedCount = itens que deveriam ser CT-e mas não puderam ser lidos.
public sealed record CtePortalListing(
    bool HasListingContainer,
    int EntryCount,
    int ExcludedByTypeCount,
    int DuplicateCount,
    int SkippedCount,
    IReadOnlyList<CollectedPublication> Publications);
