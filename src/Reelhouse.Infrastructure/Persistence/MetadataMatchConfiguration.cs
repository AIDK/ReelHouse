using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Infrastructure.Persistence;

internal sealed class MetadataMatchConfiguration : IEntityTypeConfiguration<MetadataMatch>
{
    public void Configure(EntityTypeBuilder<MetadataMatch> builder)
    {
        builder.ToTable("MetadataMatches");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.MediaFileId).IsRequired();
        builder.HasIndex(m => m.MediaFileId).IsUnique();

        builder.Property(m => m.Provider).HasMaxLength(MetadataMatch.MaxProviderLength).IsRequired();
        builder.Property(m => m.ProviderId).HasMaxLength(MetadataMatch.MaxProviderIdLength).IsRequired();
        builder.Property(m => m.Kind).IsRequired();
        builder.Property(m => m.Title).HasMaxLength(MetadataMatch.MaxTitleLength).IsRequired();
        builder.Property(m => m.Overview).HasMaxLength(MetadataMatch.MaxOverviewLength);
        builder.Property(m => m.Hidden).IsRequired();
        builder.Property(m => m.Genres).HasMaxLength(GenreList.MaxStoredLength);
        builder.Property(m => m.CollectionId).HasMaxLength(MetadataMatch.MaxProviderIdLength);
        builder.Property(m => m.CollectionName).HasMaxLength(MetadataMatch.MaxCollectionNameLength);
        builder.Property(m => m.ConfirmedUtc).IsRequired();
        builder.Property(m => m.RefreshedUtc).IsRequired();
    }
}
