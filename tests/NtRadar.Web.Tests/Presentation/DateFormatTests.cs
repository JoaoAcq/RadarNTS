using System.Globalization;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Presentation;

// Datas sempre em pt-BR, independentemente da cultura da thread (servidor em inglês, Docker etc.)
public class DateFormatTests
{
    [Theory]
    [InlineData(2026, 11, 3, "03 de nov. de 2026")]
    [InlineData(2026, 1, 15, "15 de jan. de 2026")]
    [InlineData(2026, 5, 1, "01 de mai. de 2026")]
    [InlineData(2027, 12, 31, "31 de dez. de 2027")]
    public void Long_FormatsInPortuguese(int year, int month, int day, string expected) =>
        Assert.Equal(expected, DateFormat.Long(new DateOnly(year, month, day)));

    [Fact]
    public void Short_FormatsDayMonthYear() =>
        Assert.Equal("01/10/2026", DateFormat.Short(new DateOnly(2026, 10, 1)));

    [Fact]
    public void Iso_FormatsForTimeElement() =>
        Assert.Equal("2026-10-01", DateFormat.Iso(new DateOnly(2026, 10, 1)));

    [Fact]
    public void IgnoresCurrentCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");

            Assert.Equal("03 de nov. de 2026", DateFormat.Long(new DateOnly(2026, 11, 3)));
            Assert.Equal("01/10/2026", DateFormat.Short(new DateOnly(2026, 10, 1)));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    // 01/10 00:30 em +02:00 = 30/09 22:30 UTC = 30/09 19:30 em Brasília
    [InlineData(2026, 10, 1, 0, 30, 2, "30/09/2026")]
    // 01/10 23:00 em -03:00 já é Brasília
    [InlineData(2026, 10, 1, 23, 0, -3, "01/10/2026")]
    // 02/10 01:00 em -05:00 = 02/10 06:00 UTC = 02/10 03:00 em Brasília
    [InlineData(2026, 10, 2, 1, 0, -5, "02/10/2026")]
    // 01/10 22:00 em -05:00 = 02/10 03:00 UTC = 02/10 00:00 em Brasília
    [InlineData(2026, 10, 1, 22, 0, -5, "02/10/2026")]
    public void DateTimeOffset_WithNonZeroOffset_UsesBrasiliaDate(int year, int month, int day, int hour, int minute, int offsetHours, string expected)
    {
        var moment = new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.FromHours(offsetHours));

        Assert.Equal(expected, DateFormat.Short(moment));
    }

    [Fact]
    public void DateTimeOffset_UsesBrasiliaDate()
    {
        // 01/10 02:00 UTC é 30/09 23:00 em Brasília
        var moment = new DateTimeOffset(2026, 10, 1, 2, 0, 0, TimeSpan.Zero);

        Assert.Equal("30/09/2026", DateFormat.Short(moment));
        Assert.Equal("30 de set. de 2026", DateFormat.Long(moment));
    }
}
