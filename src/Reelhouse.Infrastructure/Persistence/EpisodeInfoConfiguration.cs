using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Infrastructure.Persistence;

internal sealed class EpisodeInfoConfiguration : IEntityTypeConfiguration<EpisodeInfo>
{
    public void Configure(EntityTypeBuilder<EpisodeInfo> builder)
    {
        builder.ToTable("EpisodeInfos");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.ShowMatchId).IsRequired();
        builder.Property(e => e.ProviderId).HasMaxLength(EpisodeInfo.MaxProviderIdLength).IsRequired();
        builder.Property(e => e.Title).HasMaxLength(EpisodeInfo.MaxTitleLength).IsRequired();
        builder.Property(e => e.Overview).HasMaxLength(EpisodeInfo.MaxOverviewLength);
        builder.Property(e => e.AirDate).HasMaxLength(EpisodeInfo.MaxAirDateLength);
        builder.Property(e => e.StillPath).HasMaxLength(EpisodeInfo.MaxStillPathLength);
        builder.Property(e => e.StillFileName).HasMaxLength(40);
        builder.Ignore(e => e.HasStill);

        builder.HasIndex(e => new { e.ShowMatchId, e.Season, e.Episode }).IsUnique();

        // Removing a show's match removes its episode details.
        builder.HasOne<ShowMatch>().WithMany().HasForeignKey(e => e.ShowMatchId).OnDelete(DeleteBehavior.Cascade);
    }
}
