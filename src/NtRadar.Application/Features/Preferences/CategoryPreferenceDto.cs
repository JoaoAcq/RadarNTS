namespace NtRadar.Application.Features.Preferences;

// Categoria para os interruptores do Perfil: quantidade de NTs e se o usuário a acompanha
public sealed record CategoryPreferenceDto(Guid Id, string Code, string Name, int NoteCount, bool Selected);
