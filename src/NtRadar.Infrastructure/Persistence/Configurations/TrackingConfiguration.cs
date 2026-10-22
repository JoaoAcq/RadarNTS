using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class TrackingConfiguration : IEntityTypeConfiguration<Tracking>
{
    public void Configure(EntityTypeBuilder<Tracking> builder)
    {
        builder.ToTable("tracking");

        builder.HasKey(tracking => tracking.Id);
        builder.Property(tracking => tracking.Id).ValueGeneratedNever();

        // UserId vem do ASP.NET Core Identity; a FK para a tabela de usuários entra na T-105
        builder.Property(tracking => tracking.UserId).IsRequired();
        builder.Property(tracking => tracking.Status).IsRequired().HasConversion<int>();

        // Restrict: apagar uma NT não pode apagar em silêncio o acompanhamento e as anotações dos usuários
        builder.HasOne<TechnicalNote>()
            .WithMany()
            .HasForeignKey(tracking => tracking.TechnicalNoteId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(tracking => new { tracking.UserId, tracking.TechnicalNoteId }).IsUnique();
    }
}
