using AngleSharp.Dom;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Common;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Web.Components.Notes;
using NtRadar.Web.Presentation;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Components.Notes;

// Anotações privadas (T-502): composer com contador, lista da mais nova para a mais antiga, apagar com confirmação
public class AnnotationsPanelTests : BunitContext
{
    private static readonly Guid UserId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid NoteId = NoteDetailTestData.NoteId;
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 15, 0, 0, TimeSpan.Zero);

    private readonly FakeTrackingActions _actions = new() { AnnotationCreatedAt = Now };

    private IRenderedComponent<AnnotationsPanel> RenderPanel(params AnnotationDto[] annotations)
    {
        Services.AddSingleton<ITrackingActions>(_actions);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        return Render<AnnotationsPanel>(parameters => parameters
            .Add(p => p.UserId, UserId)
            .Add(p => p.TechnicalNoteId, NoteId)
            .Add(p => p.Annotations, annotations));
    }

    private static AnnotationDto Annotation(string text, int minutesAgo) =>
        new(Guid.NewGuid(), text, Now.AddMinutes(-minutesAgo));

    private static IElement Save(IRenderedComponent<AnnotationsPanel> cut) => cut.Find("button.annotations__save");

    [Fact]
    public void Renders_ComposerWithLabelCounterAndSaveButton()
    {
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel();

        Assert.Contains("Nova anotação", cut.Markup);
        Assert.Equal("0/10000", cut.Find(".annotations__counter").TextContent.Trim());
        Assert.Equal("Salvar anotação", Save(cut).TextContent.Trim());
        Assert.Empty(cut.FindAll("li.annotation"));
    }

    [Fact]
    public void Typing_UpdatesCounter()
    {
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel();

        cut.Find("textarea").Input("abcde");

        Assert.Equal("5/10000", cut.Find(".annotations__counter").TextContent.Trim());
    }

    [Fact]
    public void SaveButton_DisabledWhenEmptyOrBlank_EnabledWithText()
    {
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel();
        Assert.True(Save(cut).HasAttribute("disabled"));

        cut.Find("textarea").Input("   ");
        Assert.True(Save(cut).HasAttribute("disabled"));

        cut.Find("textarea").Input("conteúdo");
        Assert.False(Save(cut).HasAttribute("disabled"));
    }

    [Fact]
    public void Textarea_LimitsTheLengthToTheDomainMaximum()
    {
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel();

        Assert.Equal("10000", cut.Find("textarea").GetAttribute("maxlength"));
    }

    [Fact]
    public void Save_CallsActionWithUserIdNoteAndText_ThenClearsComposerAndListsItFirst()
    {
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel(Annotation("antiga", 120));

        cut.Find("textarea").Input("nova anotação");
        Save(cut).Click();

        cut.WaitForAssertion(() => Assert.Single(_actions.AddedAnnotations));
        Assert.Equal((UserId, NoteId, "nova anotação"),
            (_actions.AddedAnnotations[0].UserId, _actions.AddedAnnotations[0].TechnicalNoteId, _actions.AddedAnnotations[0].Text));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("li.annotation").Count));
        Assert.Equal(["nova anotação", "antiga"], cut.FindAll(".annotation__text").Select(e => e.TextContent.Trim()));
        Assert.Equal(string.Empty, cut.Find("textarea").GetAttribute("value") ?? string.Empty);
        Assert.Equal("0/10000", cut.Find(".annotations__counter").TextContent.Trim());
        Assert.True(Save(cut).HasAttribute("disabled"));
    }

    [Fact]
    public void Save_WhileSaving_DisablesTheButton()
    {
        TaskCompletionSource gate = new();
        _actions.Gate = gate.Task;
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel();

        cut.Find("textarea").Input("texto");
        Save(cut).Click();

        Assert.True(Save(cut).HasAttribute("disabled"));
        gate.SetResult();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("li.annotation")));
    }

    [Fact]
    public void Save_Failure_ShowsMessageKeepsTextAndList()
    {
        _actions.Failure = new NotFoundException("Nota técnica não encontrada.");
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel();

        cut.Find("textarea").Input("texto que não pode se perder");
        Save(cut).Click();

        cut.WaitForAssertion(() => Assert.Contains("Nota técnica não encontrada.", cut.Find(".annotations__error").TextContent));
        Assert.Equal("alert", cut.Find(".annotations__error").GetAttribute("role"));
        Assert.Equal("texto que não pode se perder", cut.Find("textarea").GetAttribute("value"));
        Assert.Empty(cut.FindAll("li.annotation"));
        Assert.False(Save(cut).HasAttribute("disabled"));
    }

    [Fact]
    public void Save_UnexpectedFailure_ShowsGenericMessageWithoutDetail()
    {
        _actions.Failure = new InvalidOperationException("detalhe interno");
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel();

        cut.Find("textarea").Input("texto");
        Save(cut).Click();

        cut.WaitForAssertion(() => Assert.Contains(ReviewErrorMessage.Unexpected, cut.Find(".annotations__error").TextContent));
        Assert.DoesNotContain("detalhe interno", cut.Markup);
    }

    [Fact]
    public void List_ShowsNewestFirstWithRelativeDate()
    {
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel(
            Annotation("a mais antiga", 60 * 26), Annotation("a mais nova", 5), Annotation("do meio", 90));

        Assert.Equal(["a mais nova", "do meio", "a mais antiga"],
            cut.FindAll(".annotation__text").Select(e => e.TextContent.Trim()));
        Assert.Equal(["há 5 minutos", "há 1 hora", "há 1 dia"],
            cut.FindAll("time.annotation__date").Select(e => e.TextContent.Trim()));
        Assert.NotNull(cut.Find("time.annotation__date").GetAttribute("datetime"));
    }

    [Fact]
    public void List_RendersTextAsPlainTextNeverAsHtml()
    {
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel(Annotation("<b>negrito</b><script>alert(1)</script>\nsegunda linha", 1));

        IElement text = cut.Find(".annotation__text");
        Assert.Empty(text.QuerySelectorAll("b, script"));
        Assert.Contains("<b>negrito</b>", text.TextContent);
        Assert.Contains("\nsegunda linha", text.TextContent);
    }

    [Fact]
    public void Delete_AsksConfirmationBeforeCalling()
    {
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel(Annotation("uma", 5), Annotation("outra", 10));

        cut.Find("button.annotation__delete").Click();

        Assert.Empty(_actions.DeletedAnnotations);
        Assert.Contains("Apagar esta anotação?", cut.Markup);
        Assert.Equal(2, cut.FindAll("li.annotation").Count);
    }

    [Fact]
    public void Delete_Cancel_KeepsTheAnnotation()
    {
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel(Annotation("uma", 5));

        cut.Find("button.annotation__delete").Click();
        cut.Find("button.annotation__confirm-no").Click();

        Assert.Empty(_actions.DeletedAnnotations);
        Assert.Empty(cut.FindAll("button.annotation__confirm-yes"));
        Assert.Single(cut.FindAll("li.annotation"));
    }

    [Fact]
    public void Delete_Confirm_CallsActionWithUserIdAndRemovesFromList()
    {
        AnnotationDto first = Annotation("uma", 5);
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel(first, Annotation("outra", 10));

        cut.Find("button.annotation__delete").Click();
        cut.Find("button.annotation__confirm-yes").Click();

        cut.WaitForAssertion(() => Assert.Single(_actions.DeletedAnnotations));
        Assert.Equal((UserId, first.Id), (_actions.DeletedAnnotations[0].UserId, _actions.DeletedAnnotations[0].AnnotationId));
        cut.WaitForAssertion(() => Assert.Equal(["outra"], cut.FindAll(".annotation__text").Select(e => e.TextContent.Trim())));
    }

    [Fact]
    public void Delete_Failure_ShowsMessageAndKeepsTheAnnotation()
    {
        _actions.Failure = new NotFoundException("Anotação não encontrada.");
        IRenderedComponent<AnnotationsPanel> cut = RenderPanel(Annotation("uma", 5));

        cut.Find("button.annotation__delete").Click();
        cut.Find("button.annotation__confirm-yes").Click();

        cut.WaitForAssertion(() => Assert.Contains("Anotação não encontrada.", cut.Find(".annotations__error").TextContent));
        Assert.Single(cut.FindAll("li.annotation"));
    }
}
