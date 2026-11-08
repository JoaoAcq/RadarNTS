using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Presentation;

// Status da coleta na barra superior: verde até 12 h, âmbar depois disso, vermelho se falhou, neutro sem dados
public class CollectionStatusDisplayTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 22, 15, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void NoRun_IsUnknownAndNeutral()
    {
        CollectionStatusDisplay display = CollectionStatusDisplay.Describe(CollectionStatusView.Unknown, Now);

        Assert.Equal(CollectionHealth.Unknown, display.Health);
        Assert.Equal(Tone.Neutral, display.Tone);
        Assert.Equal("Coleta sem registro", display.Text);
    }

    [Theory]
    [InlineData(0, "Última coleta há instantes")]
    [InlineData(25, "Última coleta há 25 min")]
    [InlineData(120, "Última coleta há 2 h")]
    [InlineData(12 * 60, "Última coleta há 12 h")]
    public void RecentSuccess_IsHealthyAndGreen(int minutesAgo, string text)
    {
        CollectionStatusDisplay display = CollectionStatusDisplay.Describe(
            new CollectionStatusView(Now.AddMinutes(-minutesAgo), true, false), Now);

        Assert.Equal(CollectionHealth.Healthy, display.Health);
        Assert.Equal(Tone.Success, display.Tone);
        Assert.Equal(text, display.Text);
    }

    [Theory]
    [InlineData(12 * 60 + 1, "Última coleta há 12 h")]
    [InlineData(30 * 60, "Última coleta há 30 h")]
    [InlineData(72 * 60, "Última coleta há 3 dias")]
    public void OldSuccess_IsStaleAndAmber(int minutesAgo, string text)
    {
        CollectionStatusDisplay display = CollectionStatusDisplay.Describe(
            new CollectionStatusView(Now.AddMinutes(-minutesAgo), true, false), Now);

        Assert.Equal(CollectionHealth.Stale, display.Health);
        Assert.Equal(Tone.Warning, display.Tone);
        Assert.Equal(text, display.Text);
    }

    [Fact]
    public void Failure_IsRedEvenWhenRecent()
    {
        CollectionStatusDisplay display = CollectionStatusDisplay.Describe(
            new CollectionStatusView(Now.AddHours(-1), false, false), Now);

        Assert.Equal(CollectionHealth.Failed, display.Health);
        Assert.Equal(Tone.Danger, display.Tone);
        Assert.Equal("Última coleta falhou há 1 h", display.Text);
    }

    [Fact]
    public void Running_IsInfoAndWinsOverLastResult()
    {
        CollectionStatusDisplay display = CollectionStatusDisplay.Describe(
            new CollectionStatusView(Now.AddHours(-20), false, true), Now);

        Assert.Equal(CollectionHealth.Running, display.Health);
        Assert.Equal(Tone.Info, display.Tone);
        Assert.Equal("Coletando agora", display.Text);
    }

    [Fact]
    public void FutureTimestamp_IsTreatedAsJustNow()
    {
        CollectionStatusDisplay display = CollectionStatusDisplay.Describe(
            new CollectionStatusView(Now.AddMinutes(5), true, false), Now);

        Assert.Equal(CollectionHealth.Healthy, display.Health);
        Assert.Equal("Última coleta há instantes", display.Text);
    }

    [Fact]
    public void EveryState_HasAnIcon()
    {
        CollectionStatusView[] views =
        [
            CollectionStatusView.Unknown,
            new(Now, true, false),
            new(Now.AddDays(-2), true, false),
            new(Now, false, false),
            new(null, null, true),
        ];

        Assert.All(views, view => Assert.False(string.IsNullOrEmpty(CollectionStatusDisplay.Describe(view, Now).Icon)));
    }
}
