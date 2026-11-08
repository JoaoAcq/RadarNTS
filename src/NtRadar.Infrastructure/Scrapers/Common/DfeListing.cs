using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Common;

// Resultado bruto da leitura da listagem por ano do portal CT-e (só as seções no escopo do ano mínimo).
// EntryCount = itens encontrados; ExcludedByTypeCount = itens de outros DF-e, descartados de propósito;
// DuplicateCount = repetições de (número, versão); SkippedCount = itens do DF-e lido que não puderam ser interpretados;
// AmbiguousCount = itens sem pista de tipo no título nem na descrição (não se sabe de qual DF-e são).
public sealed record DfeListing(
    bool HasListingContainer,
    int EntryCount,
    int ExcludedByTypeCount,
    int DuplicateCount,
    int SkippedCount,
    int AmbiguousCount,
    IReadOnlyList<CollectedPublication> Publications);
