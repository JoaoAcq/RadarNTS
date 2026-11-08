namespace NtRadar.Application.Features.Preferences;

// Substitui o conjunto de categorias acompanhadas do usuário (T-503). Lista vazia = sem preferência (todas as categorias).
// O UserId vai explícito: a ilha da Web o tira do estado de autenticação do circuito
public sealed record SetPreferredCategoriesCommand(Guid UserId, IReadOnlyList<string> CategoryCodes);
