namespace NtRadar.Web.Presentation;

// Endereços do Detalhe da NT (/notas/{id}): aba e versão ficam na URL (?aba=dev&versao={guid}), então Voltar e
// compartilhar o link funcionam. A aba padrão (resumo) e a versão mais recente não aparecem na URL
public static class NoteDetailUrl
{
    public const string SummaryTab = "resumo";

    public const string DeveloperTab = "dev";

    public const string DocumentationTab = "docs";

    // Aba desconhecida ou ausente cai no resumo
    public static string NormalizeTab(string? tab) => tab?.Trim().ToLowerInvariant() switch
    {
        DeveloperTab => DeveloperTab,
        DocumentationTab => DocumentationTab,
        _ => SummaryTab
    };

    public static string For(Guid noteId, string? tab = null, Guid? versionId = null)
    {
        string normalizedTab = NormalizeTab(tab);
        List<string> query = [];
        if (normalizedTab != SummaryTab)
        {
            query.Add($"aba={normalizedTab}");
        }

        if (versionId is { } version)
        {
            query.Add($"versao={version}");
        }

        string path = $"/notas/{noteId}";
        return query.Count == 0 ? path : $"{path}?{string.Join('&', query)}";
    }
}
