using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Playback;
using Reelhouse.Domain.Scanning;
using Reelhouse.Domain.Settings;

namespace Reelhouse.Infrastructure.Persistence;

public sealed class ReelhouseDbContext(DbContextOptions<ReelhouseDbContext> options)
    : IdentityDbContext<IdentityUser, IdentityRole, string>(options)
{
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    public DbSet<MediaLibrary> MediaLibraries => Set<MediaLibrary>();

    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();

    public DbSet<ScanJob> ScanJobs => Set<ScanJob>();

    public DbSet<MetadataOverride> MetadataOverrides => Set<MetadataOverride>();

    public DbSet<MetadataMatch> MetadataMatches => Set<MetadataMatch>();

    public DbSet<ArtworkRecord> ArtworkRecords => Set<ArtworkRecord>();

    public DbSet<ShowMatch> ShowMatches => Set<ShowMatch>();

    public DbSet<WatchProgress> WatchProgress => Set<WatchProgress>();

    public DbSet<EpisodeInfo> EpisodeInfos => Set<EpisodeInfo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ReelhouseDbContext).Assembly);
    }
}
