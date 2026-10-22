using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class AnalysisConfiguration : IEntityTypeConfiguration<Analysis>
{
    public void Configure(EntityTypeBuilder<Analysis> builder)
    {
        builder.ToTable("analysis");

        builder.HasKey(analysis => analysis.Id);
        builder.Property(analysis => analysis.Id).ValueGeneratedNever();

        builder.Property(analysis => analysis.AiModel).IsRequired();

        // Objeto JSON bruto devolvido pela IA (validado no domínio), gravado como JSONB
        builder.Property(analysis => analysis.Content).IsRequired().HasColumnType("jsonb");

        builder.Property(analysis => analysis.Impact).IsRequired().HasConversion<int>();

        // timestamptz exige offset zero no Npgsql: normaliza para UTC ao gravar
        builder.Property(analysis => analysis.GeneratedAt)
            .IsRequired()
            .HasConversion(value => value.ToUniversalTime(), value => value);

        // Restrict: uma versão com análises não é apagada por acidente (várias análises por versão: reanálises)
        builder.HasOne<NoteVersion>()
            .WithMany()
            .HasForeignKey(analysis => analysis.NoteVersionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
