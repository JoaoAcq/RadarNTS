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

        // T-104: as 4 categorias da D-09 entram pela migration (Id fixo, exigido pelo HasData);
        // outras são cadastradas depois pelo CategoryService da Application
        builder.HasData(
            new { Id = new Guid("019a0000-0000-7000-8000-000000000001"), Code = "NFE", Name = "NF-e/NFC-e" },
            new { Id = new Guid("019a0000-0000-7000-8000-000000000002"), Code = "CTE", Name = "CT-e" },
            new { Id = new Guid("019a0000-0000-7000-8000-000000000003"), Code = "MDFE", Name = "MDF-e" },
            new { Id = new Guid("019a0000-0000-7000-8000-000000000004"), Code = "NFSE", Name = "NFS-e Nacional" });
    }
}
