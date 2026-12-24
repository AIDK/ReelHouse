using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Scanning;
using Reelhouse.Domain.Settings;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Scanning;

/// <summary>The user's FFmpeg folder, stored as the <c>ffmpeg.binDirectory</c> setting. FFmpeg is never bundled.</summary>
public sealed class FfmpegSettings(ReelhouseDbContext db, TimeProvider time) : IFfmpegSettings
{
    public const string BinDirectoryKey = "ffmpeg.binDirectory";

    public async Task<string?> GetBinDirectoryAsync(CancellationToken cancellationToken)
    {
        var setting = await db.AppSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == BinDirectoryKey, cancellationToken);

        return setting is null || string.IsNullOrWhiteSpace(setting.Value) ? null : setting.Value;
    }

    public async Task SaveBinDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        var folder = ValidateBinDirectory(path);
        var now = time.GetUtcNow().UtcDateTime;

        var existing = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == BinDirectoryKey, cancellationToken);
        if (existing is null)
        {
            db.AppSettings.Add(AppSetting.Create(BinDirectoryKey, folder, now));
        }
        else
        {
            existing.Update(folder, now);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Checks the folder is a local, full path that contains ffprobe and ffmpeg. Returns the normalised path.</summary>
    public static string ValidateBinDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Enter the folder that contains ffprobe and ffmpeg.");
        }

        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            throw new ArgumentException("Network (UNC) folders are not supported. Use a local or mapped drive.");
        }

        if (!Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("Enter a full path, such as C:\\FFmpeg\\bin.");
        }

        var folder = Path.GetFullPath(path).TrimEnd('\\', '/');
        if (!Directory.Exists(folder))
        {
            throw new ArgumentException("That folder does not exist.");
        }

        var probe = OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe";
        var encoder = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        if (!File.Exists(Path.Combine(folder, probe)) || !File.Exists(Path.Combine(folder, encoder)))
        {
            throw new ArgumentException("The folder must contain both ffprobe and ffmpeg.");
        }

        if (folder.Length > AppSetting.MaxValueLength)
        {
            throw new ArgumentException("That path is too long.");
        }

        return folder;
    }
}
