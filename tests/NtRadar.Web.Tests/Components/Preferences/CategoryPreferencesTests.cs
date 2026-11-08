using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Domain.Common;
using NtRadar.Web.Components.Preferences;
using NtRadar.Web.Presentation;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Preferences;

// Ilha "Categorias acompanhadas" (T-503): interruptores com nome, ícone e contagem; salva o conjunto com o UserId do circuito
public class CategoryPreferencesTests : BunitContext
{
    private static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    private readonly FakePreferencesActions _actions = new();

    private IRenderedComponent<CategoryPreferences> RenderIsland(bool signed = true)
    {
        Services.AddSingleton<IPreferencesActions>(_actions);
        Services.AddSingleton<AuthenticationStateProvider>(new FakeAuthenticationStateProvider(signed ? UserId : null));
        return Render<CategoryPreferences>(parameters => parameters.Add(p => p.Categories, _actions.Categories));
    }

    private static IElement Switch(IRenderedComponent<CategoryPreferences> cut, string code) =>
        cut.Find($"input[type=checkbox][value={code}]");

    [Fact]
    public void Renders_OneSwitchPerCategoryWithNameIconAndNoteCount()
    {
        IRenderedComponent<CategoryPreferences> cut = RenderIsland();

        IReadOnlyList<IElement> rows = cut.FindAll("label.prefs__row");
        Assert.Equal(4, rows.Count);
        Assert.Equal(["CT-e", "MDF-e", "NF-e/NFC-e", "NFS-e Nacional"],
            rows.Select(row => row.QuerySelector(".prefs__name")!.TextContent.Trim()));
        Assert.Equal(["3 NTs", "1 NT", "12 NTs", "Nenhuma NT"],
            rows.Select(row => row.QuerySelector(".prefs__count")!.TextContent.Trim()));
        Assert.All(rows, row => Assert.NotNull(row.QuerySelector(".prefs__icon svg")));
        Assert.All(cut.FindAll("input[type=checkbox]"), input => Assert.Equal("switch", input.GetAttribute("role")));
    }

    [Fact]
    public void Renders_ExplainsThatTheTimelineUsesThemAsDefault()
    {
        IRenderedComponent<CategoryPreferences> cut = RenderIsland();

        Assert.Contains("Cronograma", cut.Find(".prefs__hint").TextContent);
    }

    [Fact]
    public void Renders_SelectedCategoriesChecked()
    {
        IRenderedComponent<CategoryPreferences> cut = RenderIsland();

        Assert.True(Switch(cut, "MDFE").HasAttribute("checked"));
        Assert.False(Switch(cut, "CTE").HasAttribute("checked"));
    }

    [Fact]
    public void Toggle_SendsFullSetWithCircuitUserId()
    {
        IRenderedComponent<CategoryPreferences> cut = RenderIsland();

        Switch(cut, "NFE").Change(true);

        cut.WaitForAssertion(() => Assert.Single(_actions.Commands));
        Assert.Equal(UserId, _actions.Commands[0].UserId);
        Assert.Equal(["MDFE", "NFE"], _actions.Commands[0].CategoryCodes);
    }

    [Fact]
    public void Toggle_LastOneOff_SendsEmptyList()
    {
        IRenderedComponent<CategoryPreferences> cut = RenderIsland();

        Switch(cut, "MDFE").Change(false);

        cut.WaitForAssertion(() => Assert.Single(_actions.Commands));
        Assert.Empty(_actions.Commands[0].CategoryCodes);
        Assert.False(Switch(cut, "MDFE").HasAttribute("checked"));
    }

    [Fact]
    public void Toggle_AfterSave_ShowsDiscreetSavedFeedback()
    {
        IRenderedComponent<CategoryPreferences> cut = RenderIsland();
        Assert.Empty(cut.FindAll(".prefs__saved"));

        Switch(cut, "CTE").Change(true);

        cut.WaitForAssertion(() => Assert.Equal("Salvo", cut.Find(".prefs__saved").TextContent.Trim()));
        Assert.True(Switch(cut, "CTE").HasAttribute("checked"));
        Assert.Empty(cut.FindAll(".prefs__error"));
    }

    [Fact]
    public void Toggle_WhileSaving_DisablesTheGroup()
    {
        TaskCompletionSource gate = new();
        _actions.Gate = gate.Task;
        IRenderedComponent<CategoryPreferences> cut = RenderIsland();

        Switch(cut, "CTE").Change(true);

        Assert.True(cut.Find("fieldset").HasAttribute("disabled"));
        gate.SetResult();
        cut.WaitForAssertion(() => Assert.False(cut.Find("fieldset").HasAttribute("disabled")));
    }

    [Fact]
    public void Failure_ShowsMessageAndRestoresPreviousSelection()
    {
        _actions.Failure = new DomainException("Categoria desconhecida.");
        IRenderedComponent<CategoryPreferences> cut = RenderIsland();

        Switch(cut, "CTE").Change(true);

        cut.WaitForAssertion(() => Assert.Contains("Categoria desconhecida.", cut.Find(".prefs__error").TextContent));
        Assert.Equal("alert", cut.Find(".prefs__error").GetAttribute("role"));
        Assert.False(Switch(cut, "CTE").HasAttribute("checked"));
        Assert.True(Switch(cut, "MDFE").HasAttribute("checked"));
        Assert.Empty(cut.FindAll(".prefs__saved"));
    }

    [Fact]
    public void UnexpectedFailure_ShowsGenericMessageWithoutTechnicalDetail()
    {
        _actions.Failure = new InvalidOperationException("detalhe interno do banco");
        IRenderedComponent<CategoryPreferences> cut = RenderIsland();

        Switch(cut, "CTE").Change(true);

        cut.WaitForAssertion(() => Assert.Contains(ReviewErrorMessage.Unexpected, cut.Find(".prefs__error").TextContent));
        Assert.DoesNotContain("detalhe interno", cut.Markup);
    }

    [Fact]
    public void Anonymous_RendersNothingAndNeverCallsAction()
    {
        IRenderedComponent<CategoryPreferences> cut = RenderIsland(signed: false);

        Assert.Empty(cut.FindAll("input"));
        Assert.Empty(_actions.Commands);
    }
}
