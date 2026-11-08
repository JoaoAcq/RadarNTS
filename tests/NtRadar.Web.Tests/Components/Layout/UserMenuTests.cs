using System.Security.Claims;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Web.Components.Layout;
using NtRadar.Web.Presentation;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Layout;

// Menu do usuário: avatar com inicial + e-mail e "Sair" (POST com antiforgery) quando logado; "Entrar" quando anônimo;
// nos dois casos, a troca de tema (claro, escuro, sistema)
public class UserMenuTests : BunitContext
{
    public UserMenuTests()
    {
        Services.AddSingleton<AntiforgeryStateProvider, FakeAntiforgeryStateProvider>();
    }

    [Fact]
    public void Anonymous_ShowsSignInLinkAndNoSignOut()
    {
        AddAuthorization();

        IRenderedComponent<UserMenu> cut = Render<UserMenu>();

        IElement signIn = cut.Find("a.user-menu__signin");
        Assert.Equal("Account/Login", signIn.GetAttribute("href"));
        Assert.Equal("Entrar", signIn.TextContent.Trim());
        Assert.Empty(cut.FindAll("form[action='Account/Logout']"));
        Assert.Empty(cut.FindAll(".avatar"));
    }

    [Fact]
    public void Anonymous_CanStillChangeTheme()
    {
        AddAuthorization();

        IRenderedComponent<UserMenu> cut = Render<UserMenu>();

        Assert.Single(cut.FindAll("form[action='Preferences/Theme']"));
    }

    [Fact]
    public void Authenticated_ShowsAvatarInitialAndEmail()
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("joao@exemplo.com");
        auth.SetClaims(new Claim(ClaimTypes.Email, "joao@exemplo.com"));

        IRenderedComponent<UserMenu> cut = Render<UserMenu>();

        Assert.Equal("J", cut.Find(".avatar").TextContent.Trim());
        Assert.Equal("true", cut.Find(".avatar").GetAttribute("aria-hidden"));
        Assert.Contains("joao@exemplo.com", cut.Find("summary").TextContent);
        Assert.Contains("joao@exemplo.com", cut.Find("summary").GetAttribute("aria-label"));
        Assert.Empty(cut.FindAll("a.user-menu__signin"));
    }

    [Fact]
    public void Authenticated_SignOutPostsWithAntiforgery()
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("joao@exemplo.com");

        IRenderedComponent<UserMenu> cut = Render<UserMenu>();

        IElement form = cut.Find("form[action='Account/Logout']");
        Assert.Equal("post", form.GetAttribute("method"));
        Assert.NotNull(form.QuerySelector($"input[type='hidden'][name='{FakeAntiforgeryStateProvider.FieldName}']"));
        Assert.Equal("/", form.QuerySelector("input[name='ReturnUrl']")!.GetAttribute("value"));
        Assert.Equal("Sair", form.QuerySelector("button[type='submit']")!.TextContent.Trim());
    }

    [Fact]
    public void Authenticated_WithoutEmailClaim_UsesNameInitial()
    {
        var auth = AddAuthorization();
        auth.SetAuthorized("maria");

        IRenderedComponent<UserMenu> cut = Render<UserMenu>();

        Assert.Equal("M", cut.Find(".avatar").TextContent.Trim());
    }

    [Theory]
    [InlineData(ThemeMode.System, "system")]
    [InlineData(ThemeMode.Light, "light")]
    [InlineData(ThemeMode.Dark, "dark")]
    public void ThemeToggle_MarksCurrentTheme(ThemeMode theme, string pressedValue)
    {
        AddAuthorization();

        IRenderedComponent<UserMenu> cut = Render<UserMenu>(parameters => parameters.Add(p => p.Theme, theme));

        IReadOnlyList<IElement> buttons = cut.FindAll("form[action='Preferences/Theme'] button[name='Theme']");
        Assert.Equal(["light", "dark", "system"], buttons.Select(button => button.GetAttribute("value")));
        Assert.Equal(["Claro", "Escuro", "Sistema"], buttons.Select(button => button.TextContent.Trim()));
        IElement pressed = Assert.Single(buttons, button => button.GetAttribute("aria-pressed") == "true");
        Assert.Equal(pressedValue, pressed.GetAttribute("value"));
    }

    [Fact]
    public void ThemeToggle_PostsWithAntiforgeryAndReturnsToCurrentPage()
    {
        AddAuthorization();
        Services.GetRequiredService<NavigationManager>().NavigateTo("cronograma?categoria=nfe#marco");

        IRenderedComponent<UserMenu> cut = Render<UserMenu>();

        IElement form = cut.Find("form[action='Preferences/Theme']");
        Assert.Equal("post", form.GetAttribute("method"));
        Assert.NotNull(form.QuerySelector($"input[type='hidden'][name='{FakeAntiforgeryStateProvider.FieldName}']"));
        Assert.Equal("/cronograma?categoria=nfe", form.QuerySelector("input[name='ReturnUrl']")!.GetAttribute("value"));
    }
}
