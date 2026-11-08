using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Common;

namespace NtRadar.Application.Tests.Common;

// "Hoje" no fuso de Brasília (UTC-3, sem horário de verão desde 2019) e a janela dos próximos 30 dias
public sealed class BrazilCalendarTests
{
    [Theory]
    [InlineData("2026-10-23T02:59:59Z", "2026-10-22")]
    [InlineData("2026-10-23T03:00:00Z", "2026-10-23")]
    [InlineData("2026-01-01T01:00:00Z", "2025-12-31")]
    public void Today_IsTheDateInBrazil(string utcNow, string expected)
    {
        FakeTimeProvider time = new(DateTimeOffset.Parse(utcNow, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), BrazilCalendar.Today(time));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void UpcomingWindow_IncludesTodayAndTheThirtiethDay(int offsetDays, bool expected)
    {
        DateOnly today = new(2026, 10, 22);

        Assert.Equal(expected, BrazilCalendar.IsWithinUpcomingWindow(today.AddDays(offsetDays), today));
    }

    [Fact]
    public void DaysUntil_IsNegativeForPastDates()
    {
        DateOnly today = new(2026, 10, 22);

        Assert.Equal(-3, BrazilCalendar.DaysUntil(today.AddDays(-3), today));
        Assert.Equal(0, BrazilCalendar.DaysUntil(today, today));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData(" curto ", "curto")]
    public void TextSnippet_TrimsAndKeepsShortTexts(string? text, string? expected)
    {
        Assert.Equal(expected, TextSnippet.Truncate(text));
    }

    [Fact]
    public void TextSnippet_CutsLongTextsAtAWordBoundary()
    {
        string snippet = TextSnippet.Truncate("um dois três quatro cinco", 12)!;

        Assert.Equal("um dois…", snippet);
    }
}
