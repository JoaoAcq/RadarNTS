namespace NtRadar.Application.Interfaces;

// Usuário logado, para os casos de uso por usuário (Perfil, acompanhamento, anotações)
// A Application não conhece o ASP.NET Core Identity: só recebe o Id (Guid de app_user)
// Implementação na Web (T-105, parte do @frontend-agent): lê o claim NameIdentifier do AuthenticationState do circuito
public interface ICurrentUser
{
    // Null quando não há usuário autenticado
    Guid? UserId { get; }
}
