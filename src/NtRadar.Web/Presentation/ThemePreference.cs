namespace NtRadar.Web.Presentation;

// Preferência de tema guardada em cookie para o SSR já renderizar <html data-theme> no tema certo (sem "piscar").
// O valor do cookie vem do navegador: só "light" e "dark" (minúsculas) são aceitos; qualquer outro segue o sistema.
public static class ThemePreference
{
    public const string CookieName = "radar-theme";

    private const string LightValue = "light";
    private const string DarkValue = "dark";
    private const string SystemValue = "system";

    // Cookie → tema; valor ausente, "system" ou desconhecido = segue o sistema
    public static ThemeMode FromCookie(string? value) => value switch
    {
        LightValue => ThemeMode.Light,
        DarkValue => ThemeMode.Dark,
        _ => ThemeMode.System
    };

    // Valor enviado pelo formulário de tema ("light", "dark" ou "system"); qualquer outro é inválido
    public static bool TryParseChoice(string? value, out ThemeMode mode)
    {
        mode = value switch
        {
            LightValue => ThemeMode.Light,
            DarkValue => ThemeMode.Dark,
            _ => ThemeMode.System
        };
        return value is LightValue or DarkValue or SystemValue;
    }

    public static string ToValue(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => LightValue,
        ThemeMode.Dark => DarkValue,
        _ => SystemValue
    };

    // Valor do atributo data-theme do <html>; null = sem atributo (o CSS segue prefers-color-scheme)
    public static string? DataTheme(ThemeMode mode) => mode == ThemeMode.System ? null : ToValue(mode);
}
