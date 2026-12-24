using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Reelhouse.Application.Configuration;

namespace Reelhouse.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    /// <summary>
    /// Creates the data folder, applies pending migrations and enables WAL journaling.
    /// Throws if migration fails, so the host does not start with an unusable database.
    /// </summary>
    public static async Task InitializeReelhouseDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;

        var options = provider.GetRequiredService<IOptions<ReelhouseOptions>>().Value;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Reelhouse.Database");

        var dataFolder = options.ResolveDataFolder();
        Directory.CreateDirectory(dataFolder);

        var db = provider.GetRequiredService<ReelhouseDbContext>();

        logger.LogInformation("Applying database migrations.");
        await db.Database.MigrateAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL;", cancellationToken);

        logger.LogInformation("Database ready. Data folder: {DataFolder}", dataFolder);
    }
}
