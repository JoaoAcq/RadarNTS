namespace NtRadar.Infrastructure.Scrapers.Nfse;

// Um item da listagem (folder_summary_view do Plone): título, descrição, tipo Plone ("File", "Document", ...),
// link do item (termina em "/view" para arquivos) e a data de "Última modificação", quando existe.
public sealed record NfseItem(string Title, string Description, Uri? Url, string Kind, DateOnly? LastModified);
