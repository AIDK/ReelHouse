using Microsoft.EntityFrameworkCore;
using Reelhouse.Domain.Settings;

namespace Reelhouse.Infrastructure.Persistence;

public sealed class ReelhouseDbContext(DbContextOptions<ReelhouseDbContext> options) : DbContext(options)
{
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ReelhouseDbContext).Assembly);
    }
}
