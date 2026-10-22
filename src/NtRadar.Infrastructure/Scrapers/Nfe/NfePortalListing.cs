using NtRadar.Application.Features.Collection;

namespace NtRadar.Infrastructure.Scrapers.Nfe;

// Resultado bruto da leitura da listagem do portal NF-e/NFC-e.
// HasListingContainer indica se a estrutura esperada da página foi encontrada (para distinguir
// listagem vazia de página de erro/layout alterado); EntryCount conta os itens encontrados,
// inclusive os descartados por não poderem ser interpretados.
public sealed record NfePortalListing(
    bool HasListingContainer,
    int EntryCount,
    IReadOnlyList<CollectedPublication> Publications);
