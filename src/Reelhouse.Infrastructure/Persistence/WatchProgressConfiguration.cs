using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reelhouse.Domain.Playback;

namespace Reelhouse.Infrastructure.Persistence;

internal sealed class WatchProgressConfiguration : IEntityTypeConfiguration<WatchProgress>
{
    public void Configure(EntityTypeBuilder<WatchProgress> builder)
    {
        builder.ToTable("WatchProgress");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.UserId).HasMaxLength(WatchProgress.MaxUserIdLength).IsRequired();
        builder.Property(p => p.MediaFileId).IsRequired();
        builder.HasIndex(p => new { p.UserId, p.MediaFileId }).IsUnique();
        builder.HasIndex(p => new { p.UserId, p.UpdatedUtc });

        // Deleting an account deletes its progress.
        builder.HasOne<IdentityUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
