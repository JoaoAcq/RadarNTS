using NtRadar.Domain.Enums;
using NtRadar.Web.Components.Ui;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Presentation;

// Todo valor de enum exibido na tela precisa de rótulo em português, ícone existente e tom
public class DisplayLabelsTests
{
    [Fact]
    public void ImpactLevel_EveryValueHasLabel() => AssertCoversEveryValue<ImpactLevel>(DisplayLabels.For);

    [Fact]
    public void AnalysisStatus_EveryValueHasLabel() => AssertCoversEveryValue<AnalysisStatus>(DisplayLabels.For);

    [Fact]
    public void MilestoneType_EveryValueHasLabel() => AssertCoversEveryValue<MilestoneType>(DisplayLabels.For);

    [Fact]
    public void TrackingStatus_EveryValueHasLabel() => AssertCoversEveryValue<TrackingStatus>(DisplayLabels.For);

    [Theory]
    [InlineData(ImpactLevel.High, "Impacto alto", Tone.Danger)]
    [InlineData(ImpactLevel.Medium, "Impacto médio", Tone.Warning)]
    [InlineData(ImpactLevel.Low, "Impacto baixo", Tone.Success)]
    public void ImpactLevel_MapsToPlannedLabelAndTone(ImpactLevel impact, string text, Tone tone)
    {
        DisplayLabel label = DisplayLabels.For(impact);

        Assert.Equal(text, label.Text);
        Assert.Equal(tone, label.Tone);
    }

    [Theory]
    [InlineData(AnalysisStatus.Completed, "Analisada", Tone.Success)]
    [InlineData(AnalysisStatus.InProgress, "Analisando", Tone.Info)]
    [InlineData(AnalysisStatus.Pending, "Na fila", Tone.Neutral)]
    [InlineData(AnalysisStatus.Failed, "Falhou", Tone.Danger)]
    public void AnalysisStatus_MapsToPlannedLabelAndTone(AnalysisStatus status, string text, Tone tone)
    {
        DisplayLabel label = DisplayLabels.For(status);

        Assert.Equal(text, label.Text);
        Assert.Equal(tone, label.Tone);
    }

    [Theory]
    [InlineData(MilestoneType.Homologation, "Homologação", Tone.Homologation)]
    [InlineData(MilestoneType.Production, "Produção", Tone.Production)]
    [InlineData(MilestoneType.Mandatory, "Obrigatoriedade", Tone.Mandatory)]
    public void MilestoneType_MapsToPlannedLabelAndTone(MilestoneType type, string text, Tone tone)
    {
        DisplayLabel label = DisplayLabels.For(type);

        Assert.Equal(text, label.Text);
        Assert.Equal(tone, label.Tone);
    }

    [Theory]
    [InlineData(TrackingStatus.NotStarted, "Não iniciada")]
    [InlineData(TrackingStatus.InProgress, "Em implementação")]
    [InlineData(TrackingStatus.Implemented, "Implementada")]
    [InlineData(TrackingStatus.NotApplicable, "Sem necessidade")]
    public void TrackingStatus_MapsToPlannedLabel(TrackingStatus status, string text) =>
        Assert.Equal(text, DisplayLabels.For(status).Text);

    [Fact]
    public void UndefinedValue_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayLabels.For((ImpactLevel)0));

    [Theory]
    [InlineData("NFE", "NF-e/NFC-e")]
    [InlineData("CTE", "CT-e")]
    [InlineData("MDFE", "MDF-e")]
    [InlineData("NFSE", "NFS-e Nacional")]
    [InlineData("nfe", "NF-e/NFC-e")]
    public void Category_KnownCodes(string code, string expected) =>
        Assert.Equal(expected, DisplayLabels.Category(code));

    [Fact]
    public void Category_UnknownCode_FallsBackToCode() =>
        Assert.Equal("XYZ", DisplayLabels.Category("XYZ"));

    [Theory]
    [InlineData("NFE", "receipt")]
    [InlineData("cte", "truck")]
    [InlineData("MDFE", "package")]
    [InlineData("NFSE", "building-2")]
    [InlineData("XYZ", "file-text")]
    public void CategoryIcon_MapsCodesToExistingIcons(string code, string expected)
    {
        Assert.Equal(expected, DisplayLabels.CategoryIcon(code));
        Assert.True(NtRadar.Web.Components.Ui.Icons.Exists(expected));
    }

    [Fact]
    public void Categories_EveryKnownCodeHasLabel()
    {
        Assert.Equal(["NFE", "CTE", "MDFE", "NFSE"], DisplayLabels.Categories.Select(category => category.Code));
        Assert.All(DisplayLabels.Categories, category => Assert.False(string.IsNullOrWhiteSpace(category.Text)));
    }

    private static void AssertCoversEveryValue<TEnum>(Func<TEnum, DisplayLabel> labelFor)
        where TEnum : struct, Enum
    {
        TEnum[] values = Enum.GetValues<TEnum>();
        List<DisplayLabel> labels = values.Select(labelFor).ToList();

        Assert.All(labels, label =>
        {
            Assert.False(string.IsNullOrWhiteSpace(label.Text));
            Assert.True(Icons.Exists(label.Icon), $"Ícone inexistente: {label.Icon}");
        });

        // Rótulos distintos: dois valores com o mesmo texto confundiriam o usuário
        Assert.Equal(values.Length, labels.Select(label => label.Text).Distinct().Count());
    }
}
