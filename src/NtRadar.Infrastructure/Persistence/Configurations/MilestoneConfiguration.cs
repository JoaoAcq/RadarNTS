using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class MilestoneConfiguration : IEntityTypeConfiguration<Milestone>
{
    public void Configure(EntityTypeBuilder<Milestone> builder)
    {
        builder.ToTable("milestone");

        builder.HasKey(milestone => milestone.Id);
        builder.Property(milestone => milestone.Id).ValueGeneratedNever();

        builder.Property(milestone => milestone.Date).IsRequired();
        builder.Property(milestone => milestone.Type).IsRequired().HasConversion<int>();
        builder.Property(milestone => milestone.Description).IsRequired();

        // Trecho do PDF de onde a IA tirou a data; nulo no cadastro manual
        builder.Property(milestone => milestone.SourceExcerpt);

        // Página do PDF onde o trecho foi achado (T-303); nula sem trecho
        builder.Property(milestone => milestone.SourcePage);
        builder.Property(milestone => milestone.IsManuallyCorrected).IsRequired();

        // Restrict: marcos (inclusive os corrigidos à mão) são histórico da versão; a substituição é regra do domínio
        builder.HasOne<NoteVersion>()
            .WithMany()
            .HasForeignKey(milestone => milestone.NoteVersionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
