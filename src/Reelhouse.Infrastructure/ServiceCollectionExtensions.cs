using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Reelhouse.Application.Configuration;
using Reelhouse.Application.Libraries;
using Reelhouse.Application.Security;
using Reelhouse.Infrastructure.Libraries;
using Reelhouse.Infrastructure.Persistence;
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

        services.AddHealthChecks()
            .AddDbContextCheck<ReelhouseDbContext>("database");

        return services;
    }
}
