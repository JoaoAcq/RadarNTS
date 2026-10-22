using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("category");

        // Id gerado no domínio (Guid v7)
        builder.HasKey(category => category.Id);
        builder.Property(category => category.Id).ValueGeneratedNever();

        builder.Property(category => category.Code).IsRequired();
        builder.Property(category => category.Name).IsRequired();

        // O domínio normaliza o código para maiúsculas, então um índice único comum basta
        builder.HasIndex(category => category.Code).IsUnique();
    }
}
