using Bunit;
using Microsoft.AspNetCore.Components;
using NtRadar.Web.Components.Notes;

namespace NtRadar.Web.Tests.Components.Notes;

// Acessibilidade do diálogo de correção: marcação da armadilha de foco (o JS do initializer a usa) e Escape
public class MilestoneCorrectionDialogTests : BunitContext
{
    [Fact]
    public void Dialog_IsModalAndMarkedForFocusTrap()
    {
        IRenderedComponent<MilestoneCorrectionDialog> cut = Render<MilestoneCorrectionDialog>(parameters => parameters
            .Add(p => p.Title, "Corrigir marco"));

        var dialog = cut.Find("[role=dialog]");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        Assert.NotNull(dialog.GetAttribute("data-focus-trap"));
        Assert.Equal("-1", dialog.GetAttribute("tabindex"));
    }

    [Fact]
    public void Escape_ClosesTheDialog()
    {
        bool cancelled = false;
        IRenderedComponent<MilestoneCorrectionDialog> cut = Render<MilestoneCorrectionDialog>(parameters => parameters
            .Add(p => p.Title, "Corrigir marco")
            .Add(p => p.OnCancel, EventCallback.Factory.Create(this, () => cancelled = true)));

        cut.Find("[role=dialog]").KeyDown("Escape");

        Assert.True(cancelled);
    }
}
