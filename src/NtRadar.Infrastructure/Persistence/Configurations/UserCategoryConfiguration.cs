using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class UserCategoryConfiguration : IEntityTypeConfiguration<UserCategory>
{
    public void Configure(EntityTypeBuilder<UserCategory> builder)
    {
        builder.ToTable("user_category");

        builder.HasKey(userCategory => userCategory.Id);
        builder.Property(userCategory => userCategory.Id).ValueGeneratedNever();

        // UserId vem do ASP.NET Core Identity; a FK para a tabela de usuários entra na T-105
        builder.Property(userCategory => userCategory.UserId).IsRequired();

        // Cascade: é só uma preferência do Perfil; sem a categoria, a preferência não faz sentido
        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(userCategory => userCategory.CategoryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(userCategory => new { userCategory.UserId, userCategory.CategoryId }).IsUnique();
    }
}
