using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Reelhouse.Application.Configuration;
using Reelhouse.Application.Artwork;
using Reelhouse.Application.Catalog;
using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Scanning;
using Reelhouse.Application.Security;
using Reelhouse.Infrastructure.Artwork;
using Reelhouse.Infrastructure.Libraries;
using Reelhouse.Infrastructure.Metadata;
using Reelhouse.Infrastructure.Persistence;
using Reelhouse.Infrastructure.Scanning;
using Reelhouse.Infrastructure.Security;

namespace Reelhouse.Infrastructure;

public static class ServiceCollectionExtensions
{
    public const string DatabaseFileName = "reelhouse.db";

    public static IServiceCollection AddReelhouseInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<ReelhouseDbContext>((provider, dbOptions) =>
        {
            var reelhouse = provider.GetRequiredService<IOptions<ReelhouseOptions>>().Value;
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(reelhouse.ResolveDataFolder(), DatabaseFileName),
                Mode = SqliteOpenMode.ReadWriteCreate,
            }.ToString();

            dbOptions
                .UseSqlite(connectionString)
                .AddInterceptors(new Persistence.BusyTimeoutInterceptor());
        });

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPathInspector, FileSystemPathInspector>();
        services.AddSingleton<LibraryPathValidator>();
        services.AddScoped<ILibraryRepository, EfLibraryRepository>();
        services.AddScoped<LibraryService>();
        services.AddScoped<IAdministratorSetup, AdministratorSetup>();
        services.AddScoped<IAdministratorRecovery, AdministratorRecovery>();
        services.AddScoped<IUserAdministration, UserAdministration>();

        services.AddSingleton<ScanQueue>();
        services.AddSingleton<IScanQueue>(provider => provider.GetRequiredService<ScanQueue>());
        services.AddSingleton<IScanFileSystem, FileSystemScanner>();
        services.AddSingleton<IMediaProber, FfprobeMediaProber>();
        services.AddScoped<IScanStore, EfScanStore>();
        services.AddScoped<IScanTargets, EfScanTargets>();
        services.AddScoped<FfmpegSettings>();
        services.AddScoped<IFfmpegSettings>(provider => provider.GetRequiredService<FfmpegSettings>());
        services.AddScoped<ScanRunner>();
        services.AddScoped<ScanService>();
        services.AddScoped<ScanJobReader>();
        services.AddSingleton<FfmpegBuildInspector>();
        services.AddHostedService<ScanBackgroundService>();
        services.AddHostedService<ScheduledScanService>();
        services.AddScoped<IMetadataOverrideStore, EfMetadataOverrideStore>();
        services.AddSingleton<LocalMetadataReader>();
        services.AddSingleton<ILocalMetadataSource>(provider => provider.GetRequiredService<LocalMetadataReader>());
        services.AddSingleton<ILocalArtworkSource, LocalArtworkReader>();
        services.AddScoped<TmdbKeyStore>();
        services.AddScoped<IMetadataApiKeyReader>(provider => provider.GetRequiredService<TmdbKeyStore>());
        services.AddHttpClient<TmdbMetadataProvider>(client => client.BaseAddress = new Uri("https://api.themoviedb.org/3/"));
        services.AddSingleton<ProviderResponseCache>();
        services.AddScoped<IMetadataProvider>(provider => new CachingMetadataProvider(
            provider.GetRequiredService<TmdbMetadataProvider>(),
            provider.GetRequiredService<ProviderResponseCache>()));
        services.AddScoped<IMetadataMatchStore, EfMetadataMatchStore>();
        services.AddScoped<IMediaItemStore, EfMediaItemStore>();
        services.AddScoped<MatchService>();
        services.AddScoped<IShowMatchStore, EfShowMatchStore>();
        services.AddScoped<ShowService>();
        services.AddScoped<LibraryMaintenanceService>();
        services.AddScoped<IEpisodeInfoStore, EfEpisodeInfoStore>();
        services.AddSingleton<Application.Removal.IMediaFileRemover, Libraries.DiskMediaFileRemover>();
        services.AddScoped<Application.Removal.IMediaRemovalStore, Libraries.EfMediaRemovalStore>();
        services.AddScoped<Application.Removal.MediaRemovalService>();
        services.AddScoped<EpisodeInfoService>();
        services.AddSingleton<AutoMatchQueue>();
        services.AddScoped<AutoMatchService>();
        services.AddHostedService<Metadata.AutoMatchBackgroundService>();
        services.AddScoped<IArtworkStore, EfArtworkStore>();
        services.AddSingleton<IArtworkFolder, ArtworkFolder>();
        services.AddSingleton<IThumbnailMaker, SystemDrawingThumbnailMaker>();
        services.AddHttpClient<IImageSource, TmdbImageSource>(client => client.BaseAddress = new Uri("https://image.tmdb.org/"))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddScoped<ArtworkService>();
        services.AddScoped<ArtworkRefreshService>();
        services.AddScoped<ICatalogStore, Catalog.EfCatalogStore>();
        services.AddScoped<CatalogService>();
        services.AddScoped<Application.Playback.PlaybackService>();
        services.AddScoped<Application.Playback.Progress.IPlaybackInfoLookup>(provider => provider.GetRequiredService<Application.Playback.PlaybackService>());
        services.AddScoped<Application.Playback.NextEpisodeService>();
        services.AddSingleton<Application.Playback.Subtitles.ISubtitleSource, Playback.Subtitles.SubtitleSource>();
        services.AddSingleton<Application.Playback.Subtitles.ISubtitleFiles, Playback.Subtitles.SubtitleFileReader>();
        services.AddSingleton<Application.Playback.Subtitles.ISubtitleConverter, Playback.Subtitles.FfmpegSubtitleConverter>();
        services.AddSingleton<Application.Playback.Subtitles.SubtitleService>();
        services.AddScoped<Application.Playback.Progress.IWatchProgressStore, Playback.EfWatchProgressStore>();
        services.AddScoped<Application.Playback.Progress.WatchProgressService>();
        services.AddSingleton<Application.Playback.Live.IStreamInspector, Playback.Live.FfprobeStreamInspector>();
        services.AddSingleton<Application.Playback.Live.ILiveSourceLookup, Playback.Live.LiveSourceLookup>();
        services.AddSingleton<Application.Playback.Live.ILiveJobStarter, Playback.Live.FfmpegLiveJobStarter>();
        services.AddSingleton<Application.Playback.Live.ILiveStorage, Playback.Live.LiveStorage>();
        services.AddSingleton<Application.Playback.Live.LiveStreamService>();
        services.AddScoped<Playback.Live.LiveSettings>();
        services.AddHostedService<Playback.Live.LiveMaintenanceService>();
        services.AddScoped<ShowCatalogService>();

        services.AddHealthChecks()
            .AddDbContextCheck<ReelhouseDbContext>("database");

        return services;
    }
}
