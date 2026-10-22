using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;
using NtRadar.Infrastructure.Identity;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class UserCategoryConfiguration : IEntityTypeConfiguration<UserCategory>
{
    public void Configure(EntityTypeBuilder<UserCategory> builder)
    {
        builder.ToTable("user_category");

        builder.HasKey(userCategory => userCategory.Id);
        builder.Property(userCategory => userCategory.Id).ValueGeneratedNever();

        // UserId vem do ASP.NET Core Identity (T-105): FK para app_user.
        // Cascade: são dados pessoais do usuário; excluir a conta (ex.: pedido do titular, LGPD) remove junto
        // o que só existe por causa dele, sem deixar linhas órfãs (as anotações caem em cascata pelo tracking)
        builder.Property(userCategory => userCategory.UserId).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(userCategory => userCategory.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // Cascade: é só uma preferência do Perfil; sem a categoria, a preferência não faz sentido
        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(userCategory => userCategory.CategoryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(userCategory => new { userCategory.UserId, userCategory.CategoryId }).IsUnique();
    }
}
