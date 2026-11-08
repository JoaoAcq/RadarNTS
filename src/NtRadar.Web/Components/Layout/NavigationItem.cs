using Microsoft.AspNetCore.Components.Routing;

namespace NtRadar.Web.Components.Layout;

// Destino do menu: o mesmo item aparece no menu lateral (Label) e na barra inferior do celular (ShortLabel)
public sealed record NavigationItem(string Href, string Label, string ShortLabel, string Icon, NavLinkMatch Match);
