using Microsoft.Extensions.Time.Testing;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Presentation;

// Contagem regressiva até um marco, sempre pela data de Brasília (UTC-3)
public class CountdownTests
{
    // 22/10/2026 12:00 em Brasília
    private static readonly DateTimeOffset Noon = new(2026, 10, 22, 15, 0, 0, TimeSpan.Zero);

    private static Countdown CreateCountdown(DateTimeOffset utcNow) => new(new FakeTimeProvider(utcNow));

    [Theory]
    [InlineData(0, "hoje", CountdownUrgency.Today)]
    [InlineData(1, "em 1 dia", CountdownUrgency.Critical)]
    [InlineData(7, "em 7 dias", CountdownUrgency.Critical)]
    [InlineData(8, "em 8 dias", CountdownUrgency.Soon)]
    [InlineData(13, "em 13 dias", CountdownUrgency.Soon)]
    [InlineData(30, "em 30 dias", CountdownUrgency.Soon)]
    [InlineData(31, "em 31 dias", CountdownUrgency.Later)]
    [InlineData(-1, "há 1 dia", CountdownUrgency.Past)]
    [InlineData(-3, "há 3 dias", CountdownUrgency.Past)]
    public void To_ReturnsTextAndUrgency(int offsetDays, string text, CountdownUrgency urgency)
    {
        Countdown countdown = CreateCountdown(Noon);
        var target = new DateOnly(2026, 10, 22).AddDays(offsetDays);

        CountdownInfo info = countdown.To(target);

        Assert.Equal(offsetDays, info.Days);
        Assert.Equal(text, info.Text);
        Assert.Equal(urgency, info.Urgency);
    }

    [Theory]
    [InlineData(CountdownUrgency.Today, Tone.Danger)]
    [InlineData(CountdownUrgency.Critical, Tone.Danger)]
    [InlineData(CountdownUrgency.Soon, Tone.Warning)]
    [InlineData(CountdownUrgency.Later, Tone.Neutral)]
    [InlineData(CountdownUrgency.Past, Tone.Neutral)]
    public void Urgency_MapsToTone(CountdownUrgency urgency, Tone tone) =>
        Assert.Equal(tone, Countdown.ToneFor(urgency));

    [Fact]
    public void Today_UsesBrasiliaDate_NotUtc()
    {
        // 23/10 01:00 UTC ainda é 22/10 22:00 em Brasília
        Countdown countdown = CreateCountdown(new DateTimeOffset(2026, 10, 23, 1, 0, 0, TimeSpan.Zero));

        Assert.Equal(new DateOnly(2026, 10, 22), countdown.Today());
        Assert.Equal("hoje", countdown.To(new DateOnly(2026, 10, 22)).Text);
    }

    [Theory]
    [InlineData("2026-10-23T02:59:59Z", 2026, 10, 22)]
    [InlineData("2026-10-23T03:00:00Z", 2026, 10, 23)]
    // Janeiro: no antigo horário de verão seria UTC-2; desde 2019 continua UTC-3
    [InlineData("2027-01-15T02:59:59Z", 2027, 1, 14)]
    [InlineData("2027-01-15T03:00:00Z", 2027, 1, 15)]
    public void Today_TurnsAtThreeAmUtc(string utcNow, int year, int month, int day)
    {
        Countdown countdown = CreateCountdown(DateTimeOffset.Parse(utcNow, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(new DateOnly(year, month, day), countdown.Today());
    }

    // Quando a Application já calculou os dias (DaysUntil dos DTOs), a tela não precisa do relógio
    [Theory]
    [InlineData(0, "hoje", CountdownUrgency.Today)]
    [InlineData(5, "em 5 dias", CountdownUrgency.Critical)]
    [InlineData(30, "em 30 dias", CountdownUrgency.Soon)]
    [InlineData(31, "em 31 dias", CountdownUrgency.Later)]
    [InlineData(-2, "há 2 dias", CountdownUrgency.Past)]
    public void FromDays_ReturnsTextAndUrgencyWithoutClock(int days, string text, CountdownUrgency urgency)
    {
        CountdownInfo info = Countdown.FromDays(days);

        Assert.Equal(days, info.Days);
        Assert.Equal(text, info.Text);
        Assert.Equal(urgency, info.Urgency);
    }

    [Fact]
    public void To_FollowsTheClock()
    {
        var clock = new FakeTimeProvider(Noon);
        var countdown = new Countdown(clock);
        var target = new DateOnly(2026, 11, 4);

        Assert.Equal("em 13 dias", countdown.To(target).Text);

        clock.Advance(TimeSpan.FromDays(16));

        Assert.Equal("há 3 dias", countdown.To(target).Text);
    }
}
