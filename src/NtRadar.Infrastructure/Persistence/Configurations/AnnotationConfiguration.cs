using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class AnnotationConfiguration : IEntityTypeConfiguration<Annotation>
{
    public void Configure(EntityTypeBuilder<Annotation> builder)
    {
        builder.ToTable("annotation");

        builder.HasKey(annotation => annotation.Id);
        builder.Property(annotation => annotation.Id).ValueGeneratedNever();

        builder.Property(annotation => annotation.Text).IsRequired().HasMaxLength(Annotation.MaxTextLength);

        // timestamptz exige offset zero no Npgsql: o domínio já grava em UTC (Annotation.Create)
        // Sem converter, para o EF traduzir .Date/.Year nas consultas
        builder.Property(annotation => annotation.CreatedAt).IsRequired();

        // Cascade: a anotação pertence ao acompanhamento; sem ele, ela não tem dono
        builder.HasOne<Tracking>()
            .WithMany()
            .HasForeignKey(annotation => annotation.TrackingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
