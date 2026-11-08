using Microsoft.AspNetCore.Components;

namespace NtRadar.Web.Components.Layout;

// Endereço da página atual sem o fragmento (#...), para ReturnUrl de formulários e âncoras da própria página
public static class CurrentLocation
{
    // Relativo à <base href="/"> ("cronograma?categoria=nfe"); a home é ""
    public static string RelativePath(NavigationManager navigation)
    {
        string relative = navigation.ToBaseRelativePath(navigation.Uri);
        int fragment = relative.IndexOf('#');
        return fragment < 0 ? relative : relative[..fragment];
    }

    // Caminho local ("/cronograma?categoria=nfe"), aceito pelo LocalReturnUrl
    public static string LocalUrl(NavigationManager navigation) => "/" + RelativePath(navigation);

    // Âncora para um elemento da página atual: com <base href="/">, "#id" sozinho apontaria para a home
    public static string Anchor(NavigationManager navigation, string id) => $"{RelativePath(navigation)}#{id}";
}
