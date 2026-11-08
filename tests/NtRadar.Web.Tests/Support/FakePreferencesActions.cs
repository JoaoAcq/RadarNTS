using NtRadar.Application.Features.Preferences;
using NtRadar.Web.Presentation;

namespace NtRadar.Web.Tests.Support;

// IPreferencesActions de mentira: lista fixa, guarda os comandos, pode falhar ou ficar esperando o teste liberar
public sealed class FakePreferencesActions : IPreferencesActions
{
    public static IReadOnlyList<CategoryPreferenceDto> DefaultCategories { get; } =
    [
        new(Guid.Parse("00000000-0000-0000-0000-0000000000c1"), "CTE", "CT-e", 3, false),
        new(Guid.Parse("00000000-0000-0000-0000-0000000000c2"), "MDFE", "MDF-e", 1, true),
        new(Guid.Parse("00000000-0000-0000-0000-0000000000c3"), "NFE", "NF-e/NFC-e", 12, false),
        new(Guid.Parse("00000000-0000-0000-0000-0000000000c4"), "NFSE", "NFS-e Nacional", 0, false),
    ];

    public IReadOnlyList<CategoryPreferenceDto> Categories { get; set; } = DefaultCategories;

    public List<SetPreferredCategoriesCommand> Commands { get; } = [];

    public Exception? ListFailure { get; set; }

    public Exception? Failure { get; set; }

    public Task? Gate { get; set; }

    public Task<IReadOnlyList<CategoryPreferenceDto>> ListCategoriesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (ListFailure is not null)
        {
            throw ListFailure;
        }

        return Task.FromResult(Categories);
    }

    public async Task SetCategoriesAsync(SetPreferredCategoriesCommand command, CancellationToken cancellationToken = default)
    {
        if (Gate is not null)
        {
            await Gate;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        Commands.Add(command);
    }
}
