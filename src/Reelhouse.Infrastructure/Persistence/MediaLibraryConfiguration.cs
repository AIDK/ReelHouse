using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reelhouse.Domain.Libraries;

namespace Reelhouse.Infrastructure.Persistence;

internal sealed class MediaLibraryConfiguration : IEntityTypeConfiguration<MediaLibrary>
{
    public void Configure(EntityTypeBuilder<MediaLibrary> builder)
    {
        builder.ToTable("MediaLibraries");

        builder.HasKey(l => l.Id);

        builder.Property(l => l.Name)
            .HasMaxLength(MediaLibrary.MaxNameLength)
            .IsRequired();

        builder.Property(l => l.Kind)
            .IsRequired();

        builder.Property(l => l.RootPath)
            .HasMaxLength(1024)
            .IsRequired();

        builder.Property(l => l.CreatedUtc)
            .IsRequired();

        // One record per exact root. Overlap rules are enforced by the application layer.
        builder.HasIndex(l => l.RootPath).IsUnique();
    }
}
