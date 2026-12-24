using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Settings;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Metadata;

/// <summary>
/// Stores the user's TMDB read access token encrypted with Windows DPAPI (current user scope).
/// The stored value is opaque; the token is never returned to the browser.
/// </summary>
public sealed class TmdbKeyStore(ReelhouseDbContext db, TimeProvider time) : IMetadataApiKeyReader
{
    public const string SettingKey = "metadata.tmdb.apiKey";

    private const int MinTokenLength = 20;
    private const int MaxTokenLength = 1024;

    public async Task<bool> HasKeyAsync(CancellationToken cancellationToken) =>
        await db.AppSettings.AnyAsync(s => s.Key == SettingKey, cancellationToken);

    public async Task<string?> ReadAsync(CancellationToken cancellationToken)
    {
        var setting = await db.AppSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == SettingKey, cancellationToken);

        if (setting is null || setting.Value.Length == 0)
        {
            return null;
        }

        var protectedBytes = Convert.FromBase64String(setting.Value);
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser));
    }

    public async Task SaveAsync(string token, CancellationToken cancellationToken)
    {
        var trimmed = token?.Trim() ?? string.Empty;
        if (trimmed.Length < MinTokenLength || trimmed.Length > MaxTokenLength)
        {
            throw new ArgumentException("Enter the TMDB API Read Access Token from your TMDB account settings.");
        }

        var protectedValue = Convert.ToBase64String(
            ProtectedData.Protect(Encoding.UTF8.GetBytes(trimmed), null, DataProtectionScope.CurrentUser));
        var now = time.GetUtcNow().UtcDateTime;

        var existing = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == SettingKey, cancellationToken);
        if (existing is null)
        {
            db.AppSettings.Add(AppSetting.Create(SettingKey, protectedValue, now));
        }
        else
        {
            existing.Update(protectedValue, now);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ClearAsync(CancellationToken cancellationToken)
    {
        var existing = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == SettingKey, cancellationToken);
        if (existing is not null)
        {
            db.AppSettings.Remove(existing);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
