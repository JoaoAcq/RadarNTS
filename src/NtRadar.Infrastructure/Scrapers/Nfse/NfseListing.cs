using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Nfse;

// Resultado da interpretação dos itens: EntryCount = itens lidos; ExcludedByTypeCount = anexos, esquemas, guias e pastas
// (descartados de propósito); DuplicateCount = repetições de (número, versão); SkippedCount = itens que parecem NT mas
// não puderam ser interpretados (sem número, sem data, ou página sem arquivo PDF).
public sealed record NfseListing(
    bool HasListingContainer,
    int EntryCount,
    int ExcludedByTypeCount,
    int DuplicateCount,
    int SkippedCount,
    IReadOnlyList<CollectedPublication> Publications);
