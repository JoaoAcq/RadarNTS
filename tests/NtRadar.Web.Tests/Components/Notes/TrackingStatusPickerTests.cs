using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Common;
using NtRadar.Domain.Common;
using NtRadar.Domain.Enums;
using NtRadar.Web.Components.Notes;
using NtRadar.Web.Presentation;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Notes;

// Ilha "Meu acompanhamento" (T-501): 4 cartões-rádio, salva ao clicar, passa o UserId do circuito no comando
public class TrackingStatusPickerTests : BunitContext
{
    private static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid NoteId = NoteDetailTestData.NoteId;

    private readonly FakeTrackingActions _actions = new();

    private IRenderedComponent<TrackingStatusPicker> RenderPicker(TrackingStatus status = TrackingStatus.NotStarted, bool signed = true)
    {
        Services.AddSingleton<ITrackingActions>(_actions);
        Services.AddSingleton<TimeProvider>(TimeProvider.System);
        Services.AddSingleton<AuthenticationStateProvider>(new FakeAuthenticationStateProvider(signed ? UserId : null));
        return Render<TrackingStatusPicker>(parameters => parameters
            .Add(p => p.TechnicalNoteId, NoteId)
            .Add(p => p.Status, status));
    }

    private static IElement Radio(IRenderedComponent<TrackingStatusPicker> cut, TrackingStatus status) =>
        cut.Find($"input[type=radio][value={status}]");

    [Fact]
    public void Renders_FourRadioCardsWithLabelIconAndDescription()
    {
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker();

        Assert.Contains("Meu acompanhamento", cut.Markup);
        Assert.Contains("Visível só para você", cut.Markup);
        IReadOnlyList<IElement> cards = cut.FindAll("label.tracking__card");
        Assert.Equal(4, cards.Count);
        Assert.Equal(["Não iniciada", "Em implementação", "Implementada", "Sem necessidade"],
            cards.Select(card => card.QuerySelector(".tracking__label")!.TextContent.Trim()));
        Assert.All(cards, card =>
        {
            Assert.NotNull(card.QuerySelector("svg"));
            Assert.False(string.IsNullOrWhiteSpace(card.QuerySelector(".tracking__description")!.TextContent));
        });
        Assert.NotNull(cut.Find("fieldset"));
    }

    [Theory]
    [InlineData(TrackingStatus.NotStarted)]
    [InlineData(TrackingStatus.InProgress)]
    [InlineData(TrackingStatus.Implemented)]
    [InlineData(TrackingStatus.NotApplicable)]
    public void Renders_CurrentStatusChecked(TrackingStatus current)
    {
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker(current);

        foreach (TrackingStatus status in Enum.GetValues<TrackingStatus>())
        {
            Assert.Equal(status == current, Radio(cut, status).HasAttribute("checked"));
        }
    }

    [Fact]
    public void Click_SendsCommandWithStatusNoteAndCircuitUserId()
    {
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker();

        Radio(cut, TrackingStatus.Implemented).Change(true);

        cut.WaitForAssertion(() => Assert.Single(_actions.Commands));
        Assert.Equal((UserId, NoteId, TrackingStatus.Implemented),
            (_actions.Commands[0].UserId, _actions.Commands[0].TechnicalNoteId, _actions.Commands[0].Status));
    }

    [Fact]
    public void Click_AfterSave_ShowsDiscreetSavedFeedbackAndKeepsSelection()
    {
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker();
        Assert.Empty(cut.FindAll(".tracking__saved"));

        Radio(cut, TrackingStatus.InProgress).Change(true);

        cut.WaitForAssertion(() => Assert.Equal("Salvo", cut.Find(".tracking__saved").TextContent.Trim()));
        Assert.True(Radio(cut, TrackingStatus.InProgress).HasAttribute("checked"));
        Assert.Empty(cut.FindAll(".tracking__error"));
    }

    [Fact]
    public void Click_OnCurrentStatus_DoesNotCallAction()
    {
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker(TrackingStatus.Implemented);

        Radio(cut, TrackingStatus.Implemented).Change(true);

        Assert.Empty(_actions.Commands);
        Assert.Empty(cut.FindAll(".tracking__saved"));
    }

    [Fact]
    public void Click_WhileSaving_DisablesTheGroup()
    {
        TaskCompletionSource gate = new();
        _actions.Gate = gate.Task;
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker();

        Radio(cut, TrackingStatus.InProgress).Change(true);

        Assert.True(cut.Find("fieldset").HasAttribute("disabled"));
        gate.SetResult();
        cut.WaitForAssertion(() => Assert.False(cut.Find("fieldset").HasAttribute("disabled")));
    }

    [Fact]
    public void Failure_ShowsErrorMessageAndRestoresPreviousStatus()
    {
        _actions.Failure = new NotFoundException("Nota técnica não encontrada.");
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker(TrackingStatus.InProgress);

        Radio(cut, TrackingStatus.Implemented).Change(true);

        cut.WaitForAssertion(() => Assert.Contains("Nota técnica não encontrada.", cut.Find(".tracking__error").TextContent));
        Assert.Equal("alert", cut.Find(".tracking__error").GetAttribute("role"));
        Assert.True(Radio(cut, TrackingStatus.InProgress).HasAttribute("checked"));
        Assert.False(Radio(cut, TrackingStatus.Implemented).HasAttribute("checked"));
        Assert.Empty(cut.FindAll(".tracking__saved"));
    }

    [Fact]
    public void UnexpectedFailure_ShowsGenericMessageWithoutTechnicalDetail()
    {
        _actions.Failure = new InvalidOperationException("detalhe interno do banco");
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker();

        Radio(cut, TrackingStatus.Implemented).Change(true);

        cut.WaitForAssertion(() => Assert.Contains(ReviewErrorMessage.Unexpected, cut.Find(".tracking__error").TextContent));
        Assert.DoesNotContain("detalhe interno", cut.Markup);
    }

    [Fact]
    public void DomainFailure_ShowsItsPortugueseMessage()
    {
        _actions.Failure = new DomainException("Usuário é obrigatório.");
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker();

        Radio(cut, TrackingStatus.Implemented).Change(true);

        cut.WaitForAssertion(() => Assert.Contains("Usuário é obrigatório.", cut.Find(".tracking__error").TextContent));
    }

    [Fact]
    public void Anonymous_RendersNothingAndNeverCallsAction()
    {
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker(signed: false);

        Assert.Empty(cut.FindAll("input"));
        Assert.DoesNotContain("Meu acompanhamento", cut.Markup);
        Assert.Empty(_actions.Commands);
    }

    [Fact]
    public void Renders_AnnotationsPanelInTheSameCardWithTheCircuitUserId()
    {
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker();

        Assert.NotNull(cut.Find(".tracking .annotations"));

        cut.Find("textarea").Input("minha nota");
        cut.Find("button.annotations__save").Click();

        cut.WaitForAssertion(() => Assert.Single(_actions.AddedAnnotations));
        Assert.Equal(UserId, _actions.AddedAnnotations[0].UserId);
    }

    [Fact]
    public void Anonymous_HasNoAnnotationComposer()
    {
        IRenderedComponent<TrackingStatusPicker> cut = RenderPicker(signed: false);

        Assert.Empty(cut.FindAll("textarea"));
    }
}
