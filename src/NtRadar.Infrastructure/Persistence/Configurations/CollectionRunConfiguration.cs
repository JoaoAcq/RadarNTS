using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NtRadar.Infrastructure.Persistence.Entities;

namespace NtRadar.Infrastructure.Persistence.Configurations;

public sealed class CollectionRunConfiguration : IEntityTypeConfiguration<CollectionRunEntity>
{
    public void Configure(EntityTypeBuilder<CollectionRunEntity> builder)
    {
        builder.ToTable("collection_run");

        // Id gerado pela Application (Guid v7)
        builder.HasKey(run => run.Id);
        builder.Property(run => run.Id).ValueGeneratedNever();

        // timestamptz com offset zero (o CollectionRunRecord grava em UTC), sem conversor
        builder.Property(run => run.StartedAt).IsRequired();
        builder.Property(run => run.FinishedAt).IsRequired();
        builder.Property(run => run.Outcome).IsRequired().HasConversion<int>();

        // A barra superior lê a última execução (e a última com sucesso)
        builder.HasIndex(run => run.FinishedAt);
    }
}
