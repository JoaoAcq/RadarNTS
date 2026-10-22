namespace NtRadar.Web.Components.Ui;

// Montagem de listas de classes CSS para os componentes-base
public static class Css
{
    // Junta as classes não vazias com espaço
    public static string Join(params string?[] classes) =>
        string.Join(' ', classes.Where(item => !string.IsNullOrWhiteSpace(item)).Select(item => item!.Trim()));

    // Junta a classe base com uma "class" vinda de atributos extras (que o componente não deve perder)
    public static string WithExtraClass(string baseClass, IReadOnlyDictionary<string, object>? attributes) =>
        attributes is not null && attributes.TryGetValue("class", out object? extra)
            ? Join(baseClass, extra?.ToString())
            : baseClass;

    // Atributos extras sem "class" (já incorporada por WithExtraClass)
    public static IReadOnlyDictionary<string, object>? WithoutClass(IReadOnlyDictionary<string, object>? attributes) =>
        attributes is null || !attributes.ContainsKey("class")
            ? attributes
            : attributes.Where(pair => pair.Key != "class").ToDictionary(pair => pair.Key, pair => pair.Value);

    public static string ToneModifier(string block, Presentation.Tone tone) =>
        $"{block}--{tone.ToString().ToLowerInvariant()}";
}
