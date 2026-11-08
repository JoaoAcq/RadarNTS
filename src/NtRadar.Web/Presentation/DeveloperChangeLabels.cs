using NtRadar.Application.Features.Analysis;

namespace NtRadar.Web.Presentation;

// Títulos dos grupos da aba "Análise para desenvolvedores"
public static class DeveloperChangeLabels
{
    // Ordem de exibição: tipos específicos primeiro, "Outras mudanças" por último
    public static IReadOnlyList<DeveloperChangeKind> DisplayOrder { get; } =
    [
        DeveloperChangeKind.Layout,
        DeveloperChangeKind.Field,
        DeveloperChangeKind.ValidationRule,
        DeveloperChangeKind.WebService,
        DeveloperChangeKind.Schema,
        DeveloperChangeKind.Other
    ];

    public static string Title(DeveloperChangeKind kind) => kind switch
    {
        DeveloperChangeKind.Layout => "Layout",
        DeveloperChangeKind.Field => "Campos",
        DeveloperChangeKind.ValidationRule => "Regras de validação",
        DeveloperChangeKind.WebService => "Web services",
        DeveloperChangeKind.Schema => "Schemas",
        _ => "Outras mudanças"
    };
}
