using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Playback.Conversion;
using Reelhouse.Domain.Settings;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Playback;

/// <summary>The size cap of the converted-copies cache, stored as the <c>audio.cacheMaxGb</c> setting.</summary>
public sealed class AudioCacheSettings(ReelhouseDbContext db, TimeProvider time)
{
    public const string MaxGbKey = "audio.cacheMaxGb";
    public const int MinGb = 1;
    public const int MaxGb = 2000;
    public const int DefaultGb = (int)(ConversionRules.DefaultMaxCacheBytes / (1024 * 1024 * 1024));

    private const long BytesPerGb = 1024L * 1024 * 1024;

    public async Task<int> GetMaxGbAsync(CancellationToken cancellationToken)
    {
        var setting = await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == MaxGbKey, cancellationToken);
        return setting is not null && int.TryParse(setting.Value, out var gb) && gb is >= MinGb and <= MaxGb ? gb : DefaultGb;
    }

    public async Task<long> GetMaxBytesAsync(CancellationToken cancellationToken) =>
        await GetMaxGbAsync(cancellationToken) * BytesPerGb;

    public async Task SaveMaxGbAsync(int gigabytes, CancellationToken cancellationToken)
    {
        if (gigabytes is < MinGb or > MaxGb)
        {
            throw new ArgumentException($"Enter a size between {MinGb} and {MaxGb} GB.");
        }

        var now = time.GetUtcNow().UtcDateTime;
        var value = gigabytes.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var existing = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == MaxGbKey, cancellationToken);
        if (existing is null)
        {
            db.AppSettings.Add(AppSetting.Create(MaxGbKey, value, now));
        }
        else
        {
            existing.Update(value, now);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
