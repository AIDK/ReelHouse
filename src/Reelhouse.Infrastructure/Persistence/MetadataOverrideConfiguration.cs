using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Infrastructure.Persistence;

internal sealed class MetadataOverrideConfiguration : IEntityTypeConfiguration<MetadataOverride>
{
    public void Configure(EntityTypeBuilder<MetadataOverride> builder)
    {
        builder.ToTable("MetadataOverrides");

        builder.HasKey(o => o.Id);

        builder.Property(o => o.MediaFileId).IsRequired();
        builder.HasIndex(o => o.MediaFileId).IsUnique();

        builder.Property(o => o.Title).HasMaxLength(MetadataOverride.MaxTitleLength);
        builder.Property(o => o.UpdatedUtc).IsRequired();
    }
}
