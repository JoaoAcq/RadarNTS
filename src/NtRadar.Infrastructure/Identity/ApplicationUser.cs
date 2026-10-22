using Microsoft.AspNetCore.Identity;

namespace NtRadar.Infrastructure.Identity;

// Usuário do ASP.NET Core Identity com Id Guid (tabela app_user)
// O domínio não conhece esta classe: UserCategory e Tracking guardam só o UserId
public sealed class ApplicationUser : IdentityUser<Guid>
{
}
