using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Presentation;

// Datas relativas das anotações (T-502)
public class RelativeTimeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, "há instantes")]
    [InlineData(59, "há instantes")]
    [InlineData(60, "há 1 minuto")]
    [InlineData(5 * 60, "há 5 minutos")]
    [InlineData(59 * 60 + 59, "há 59 minutos")]
    [InlineData(3600, "há 1 hora")]
    [InlineData(5 * 3600, "há 5 horas")]
    [InlineData(23 * 3600 + 3599, "há 23 horas")]
    [InlineData(86400, "há 1 dia")]
    [InlineData(3 * 86400, "há 3 dias")]
    [InlineData(29 * 86400, "há 29 dias")]
    public void Ago_FormatsTheElapsedTime(int secondsAgo, string expected)
    {
        Assert.Equal(expected, RelativeTime.Ago(Now.AddSeconds(-secondsAgo), Now));
    }

    [Fact]
    public void Ago_ThirtyDaysOrMore_ShowsTheShortDate()
    {
        Assert.Equal("09/10/2026", RelativeTime.Ago(new DateTimeOffset(2026, 10, 9, 15, 0, 0, TimeSpan.Zero), Now));
    }

    [Fact]
    public void Ago_FutureMoment_ShowsJustNow()
    {
        Assert.Equal("há instantes", RelativeTime.Ago(Now.AddMinutes(5), Now));
    }
}
