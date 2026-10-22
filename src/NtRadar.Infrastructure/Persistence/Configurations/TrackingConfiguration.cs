using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;
using NtRadar.Infrastructure.Identity;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class TrackingConfiguration : IEntityTypeConfiguration<Tracking>
{
    public void Configure(EntityTypeBuilder<Tracking> builder)
    {
        builder.ToTable("tracking");

        builder.HasKey(tracking => tracking.Id);
        builder.Property(tracking => tracking.Id).ValueGeneratedNever();

        // UserId vem do ASP.NET Core Identity (T-105): FK para app_user.
        // Cascade: são dados pessoais do usuário; excluir a conta (ex.: pedido do titular, LGPD) remove junto
        // o que só existe por causa dele, sem deixar linhas órfãs (as anotações caem em cascata pelo tracking)
        builder.Property(tracking => tracking.UserId).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(tracking => tracking.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(tracking => tracking.Status).IsRequired().HasConversion<int>();

        // Restrict: apagar uma NT não pode apagar em silêncio o acompanhamento e as anotações dos usuários
        builder.HasOne<TechnicalNote>()
            .WithMany()
            .HasForeignKey(tracking => tracking.TechnicalNoteId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(tracking => new { tracking.UserId, tracking.TechnicalNoteId }).IsUnique();
    }
}
