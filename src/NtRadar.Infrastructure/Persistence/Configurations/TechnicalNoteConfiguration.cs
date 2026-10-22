using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Domain.Entities;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class TechnicalNoteConfiguration : IEntityTypeConfiguration<TechnicalNote>
{
    public void Configure(EntityTypeBuilder<TechnicalNote> builder)
    {
        builder.ToTable("technical_note");

        builder.HasKey(note => note.Id);
        builder.Property(note => note.Id).ValueGeneratedNever();

        // citext: "NTC 2026.001" e "ntc 2026.001" são o mesmo número (índice único e buscas sem diferenciar maiúsculas)
        builder.Property(note => note.Number).IsRequired().HasColumnType("citext");
        builder.Property(note => note.Title).IsRequired();

        // Restrict: apagar uma categoria não pode levar junto as NTs (e o histórico de versões e marcos)
        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(note => note.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(note => new { note.CategoryId, note.Number }).IsUnique();
    }
}
