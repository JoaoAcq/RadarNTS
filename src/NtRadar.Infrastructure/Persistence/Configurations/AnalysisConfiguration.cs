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

        // T-305: duas promoções simultâneas de marco não verificado reescrevem o conteúdo da mesma análise; a segunda é recusada
        builder.HasXminConcurrencyToken();

        builder.Property(analysis => analysis.AiModel).IsRequired();

        // Conteúdo validado da análise (NoteAnalysisContentJson, T-303; objeto JSON conferido no domínio), gravado como JSONB
        builder.Property(analysis => analysis.Content).IsRequired().HasColumnType("jsonb");

        builder.Property(analysis => analysis.Impact).IsRequired().HasConversion<int>();

        // timestamptz exige offset zero no Npgsql: o domínio já grava em UTC (Analysis.Create)
        // Sem converter, para o EF traduzir .Date/.Year nas consultas
        builder.Property(analysis => analysis.GeneratedAt).IsRequired();

        // Restrict: uma versão com análises não é apagada por acidente (várias análises por versão: reanálises)
        builder.HasOne<NoteVersion>()
            .WithMany()
            .HasForeignKey(analysis => analysis.NoteVersionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
