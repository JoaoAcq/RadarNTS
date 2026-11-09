using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class NoteVersionConfiguration : IEntityTypeConfiguration<NoteVersion>
{
    public void Configure(EntityTypeBuilder<NoteVersion> builder)
    {
        builder.ToTable("note_version");

        builder.HasKey(version => version.Id);
        builder.Property(version => version.Id).ValueGeneratedNever();

        // T-305: análise, coleta e revisão humana alteram o estado da mesma versão; a gravação sobre leitura antiga é recusada
        builder.HasXminConcurrencyToken();

        // Version já chega em minúsculas do domínio; nula quando o portal não informa versão
        builder.Property(version => version.Version);
        builder.Property(version => version.PublishedOn).IsRequired();
        builder.Property(version => version.PdfUrl).IsRequired().HasConversion<string>();

        // SHA-256 em hexadecimal minúsculo (64 caracteres, validado no domínio)
        builder.Property(version => version.PdfSha256).HasMaxLength(64).IsFixedLength();

        builder.Property(version => version.AnalysisStatus).IsRequired().HasConversion<int>();
        builder.Property(version => version.NeedsReanalysis).IsRequired();

        // Início da análise em andamento (timestamptz, UTC pelo domínio); nulo fora de InProgress (T-303)
        builder.Property(version => version.AnalysisStartedAt);

        // Tentativas de análise desde a última conclusão/revisão e marcos a revisar (review da T-303)
        builder.Property(version => version.AnalysisAttempts).IsRequired();
        builder.Property(version => version.RequiresMilestoneReview).IsRequired();

        // T-702: o coletor procura versões já gravadas pelo hash do PDF (não único: cadastros antigos podem repetir)
        builder.HasIndex(version => version.PdfSha256);

        // Restrict: versões são histórico; apagar uma NT com versões precisa ser explícito
        builder.HasOne<TechnicalNote>()
            .WithMany()
            .HasForeignKey(version => version.TechnicalNoteId)
            .OnDelete(DeleteBehavior.Restrict);

        // NULLS NOT DISTINCT: uma NT sem versão (Version nula) também não pode ser registrada duas vezes
        builder.HasIndex(version => new { version.TechnicalNoteId, version.Version })
            .IsUnique()
            .AreNullsDistinct(false);
    }
}
