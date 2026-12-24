using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Infrastructure.Persistence;

internal sealed class ArtworkRecordConfiguration : IEntityTypeConfiguration<ArtworkRecord>
{
    public void Configure(EntityTypeBuilder<ArtworkRecord> builder)
    {
        builder.ToTable("ArtworkRecords");

        builder.HasKey(a => a.Id);

        builder.Property(a => a.MetadataMatchId).IsRequired();
        builder.Property(a => a.Kind).IsRequired();
        builder.HasIndex(a => new { a.MetadataMatchId, a.Kind }).IsUnique();

        builder.Property(a => a.FileName).HasMaxLength(40).IsRequired();
        builder.Property(a => a.SourceHash).HasMaxLength(ArtworkRecord.SourceHashLength).IsRequired();
        builder.Property(a => a.CreatedUtc).IsRequired();
    }
}
