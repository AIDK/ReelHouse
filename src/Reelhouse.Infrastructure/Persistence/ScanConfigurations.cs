using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reelhouse.Domain.Scanning;

namespace Reelhouse.Infrastructure.Persistence;

internal sealed class MediaFileConfiguration : IEntityTypeConfiguration<MediaFile>
{
    public void Configure(EntityTypeBuilder<MediaFile> builder)
    {
        builder.ToTable("MediaFiles");

        builder.HasKey(f => f.Id);

        // Paths are compared without case, as Windows does. The unique index enforces one record per file.
        builder.Property(f => f.Path)
            .HasMaxLength(1024)
            .UseCollation("NOCASE")
            .IsRequired();

        builder.HasIndex(f => f.Path).IsUnique();
        builder.HasIndex(f => f.LibraryId);

        builder.Property(f => f.LibraryId).IsRequired();
        builder.Property(f => f.Status).IsRequired();
        builder.Property(f => f.ProbeStatus).IsRequired();
        builder.Property(f => f.ProbeError).HasMaxLength(MediaFile.MaxProbeErrorLength);
        builder.Property(f => f.Container).HasMaxLength(128);
        builder.Property(f => f.VideoCodec).HasMaxLength(64);
        builder.Property(f => f.AudioCodec).HasMaxLength(64);
        builder.Property(f => f.FirstSeenUtc).IsRequired();
        builder.Property(f => f.LastSeenUtc).IsRequired();
    }
}

internal sealed class ScanJobConfiguration : IEntityTypeConfiguration<ScanJob>
{
    public void Configure(EntityTypeBuilder<ScanJob> builder)
    {
        builder.ToTable("ScanJobs");

        builder.HasKey(j => j.Id);

        builder.Property(j => j.LibraryId).IsRequired();
        builder.Property(j => j.Status).IsRequired();
        builder.Property(j => j.CreatedUtc).IsRequired();
        builder.Property(j => j.ErrorSummary).HasMaxLength(ScanJob.MaxErrorSummaryLength);

        builder.HasIndex(j => j.Status);
        builder.HasIndex(j => j.LibraryId);
    }
}
