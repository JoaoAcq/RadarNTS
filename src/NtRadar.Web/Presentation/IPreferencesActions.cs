using NtRadar.Application.Features.Preferences;

namespace NtRadar.Web.Presentation;

// Ações do Perfil (T-503) que a página e a ilha de categorias chamam. Interface própria da Web para os testes de componente
// (bUnit) trocarem a implementação; a real só delega ao CategoryPreferenceService num escopo de DI próprio.
// O UserId vai explícito (tirado do estado de autenticação do circuito). Erros esperados chegam como DomainException
public interface IPreferencesActions
{
    // Todas as categorias com a contagem de NTs e a marca de acompanhada do usuário
    Task<IReadOnlyList<CategoryPreferenceDto>> ListCategoriesAsync(Guid userId, CancellationToken cancellationToken = default);

    // Substitui o conjunto de categorias acompanhadas (lista vazia = todas, no Cronograma)
    Task SetCategoriesAsync(SetPreferredCategoriesCommand command, CancellationToken cancellationToken = default);
}
