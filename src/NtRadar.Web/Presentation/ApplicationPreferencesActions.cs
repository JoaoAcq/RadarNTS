using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.Preferences;

namespace NtRadar.Web.Presentation;

// Implementação real: um escopo de DI por ação (como ApplicationTrackingActions) e o UserId explícito
public sealed class ApplicationPreferencesActions(IServiceScopeFactory scopeFactory) : IPreferencesActions
{
    public async Task<IReadOnlyList<CategoryPreferenceDto>> ListCategoriesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CategoryPreferenceService>().ListAsync(userId, cancellationToken);
    }

    public async Task SetCategoriesAsync(SetPreferredCategoriesCommand command, CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CategoryPreferenceService>().SetPreferredCategoriesAsync(command, cancellationToken);
    }
}
