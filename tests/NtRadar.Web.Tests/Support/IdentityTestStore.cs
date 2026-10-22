using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NtRadar.Infrastructure.Identity;

namespace NtRadar.Web.Tests.Support;

// Contexto EF Core InMemory só com as tabelas do Identity, para os testes rodarem sem PostgreSQL
// Mesmo usuário (ApplicationUser, Id Guid) e mesma versão de esquema (Version1, sem passkeys) da aplicação
public sealed class IdentityTestStore(DbContextOptions<IdentityTestStore> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    protected override Version SchemaVersion => IdentitySchemaVersions.Version1;
}
