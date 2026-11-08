using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Presentation;

// Valor do cookie de tema: só "light" e "dark" mudam o data-theme; qualquer outro valor segue o sistema
public class ThemePreferenceTests
{
    [Theory]
    [InlineData("light", ThemeMode.Light)]
    [InlineData("dark", ThemeMode.Dark)]
    [InlineData(null, ThemeMode.System)]
    [InlineData("", ThemeMode.System)]
    [InlineData("system", ThemeMode.System)]
    [InlineData("DARK", ThemeMode.System)]
    [InlineData("roxo", ThemeMode.System)]
    [InlineData("dark\" onload=\"x", ThemeMode.System)]
    public void FromCookie_AcceptsOnlyKnownValues(string? value, ThemeMode expected) =>
        Assert.Equal(expected, ThemePreference.FromCookie(value));

    [Theory]
    [InlineData(ThemeMode.Light, "light")]
    [InlineData(ThemeMode.Dark, "dark")]
    [InlineData(ThemeMode.System, null)]
    public void DataTheme_IsNullWhenFollowingSystem(ThemeMode mode, string? expected) =>
        Assert.Equal(expected, ThemePreference.DataTheme(mode));

    [Theory]
    [InlineData("light", true, ThemeMode.Light)]
    [InlineData("dark", true, ThemeMode.Dark)]
    [InlineData("system", true, ThemeMode.System)]
    [InlineData("", false, ThemeMode.System)]
    [InlineData(null, false, ThemeMode.System)]
    [InlineData("auto", false, ThemeMode.System)]
    public void TryParseChoice_ValidatesFormValue(string? value, bool valid, ThemeMode expected)
    {
        Assert.Equal(valid, ThemePreference.TryParseChoice(value, out ThemeMode mode));
        Assert.Equal(expected, mode);
    }

    [Theory]
    [InlineData(ThemeMode.Light, "light")]
    [InlineData(ThemeMode.Dark, "dark")]
    [InlineData(ThemeMode.System, "system")]
    public void ToValue_RoundTrips(ThemeMode mode, string value)
    {
        Assert.Equal(value, ThemePreference.ToValue(mode));
        Assert.True(ThemePreference.TryParseChoice(value, out ThemeMode parsed));
        Assert.Equal(mode, parsed);
    }
}
