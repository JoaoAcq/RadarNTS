using Microsoft.AspNetCore.Components.Routing;

namespace NtRadar.Web.Components.Layout;

// Os 4 destinos do produto (plano de telas §3.2), na ordem do menu. Href relativo à <base href="/">.
public static class NavigationItems
{
    public static IReadOnlyList<NavigationItem> All { get; } =
    [
        new("", "Visão geral", "Visão geral", "layout-dashboard", NavLinkMatch.All),
        new("notas", "Notas Técnicas", "Notas", "file-text", NavLinkMatch.Prefix),
        new("cronograma", "Cronograma", "Cronograma", "calendar", NavLinkMatch.Prefix),
        new("perfil", "Meu perfil", "Perfil", "user", NavLinkMatch.Prefix),
    ];
}
