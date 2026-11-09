namespace NtRadar.Infrastructure.Scrapers.Nfse;

// Uma página da listagem: HasListingContainer indica se a estrutura esperada (#content-core) foi encontrada
// (distingue pasta vazia de página de erro); NextPage é o link "Próximo" da paginação, quando há.
public sealed record NfsePage(bool HasListingContainer, IReadOnlyList<NfseItem> Items, Uri? NextPage);
