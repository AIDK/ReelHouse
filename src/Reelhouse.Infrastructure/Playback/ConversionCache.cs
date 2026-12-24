using Microsoft.Extensions.Options;
using Reelhouse.Application.Configuration;
using Reelhouse.Application.Playback.Conversion;

namespace Reelhouse.Infrastructure.Playback;

/// <summary>
/// Converted copies live in the data folder under <c>audio-cache</c>, never beside media files. File names
/// are built from validated keys, and every path is checked to stay inside the folder.
/// </summary>
public sealed class ConversionCache(IOptions<ReelhouseOptions> options) : IConversionCache
{
    private const string Extension = ".mp4";
    private const string PartialExtension = ".partial";

    private string Root => Path.Combine(options.Value.ResolveDataFolder(), "audio-cache");

    public bool Exists(string key) => File.Exists(PathFor(key));

    public string? Open(string key)
    {
        var path = PathFor(key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            // The write time doubles as "last used", so the least recently watched copy is removed first.
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
        }
        catch (IOException)
        {
            // Another request may be reading it; the stamp is only a hint.
        }
        catch (UnauthorizedAccessException)
        {
            // Same: ignore.
        }

        return path;
    }

    public string NewTempPath(string key)
    {
        Directory.CreateDirectory(Root);
        return Resolve(key + "-" + Guid.NewGuid().ToString("N")[..8] + PartialExtension, requireKey: false);
    }

    public void Commit(string tempPath, string key)
    {
        EnsureInside(tempPath);
        File.Move(tempPath, PathFor(key), overwrite: true);
    }

    public void DiscardTemp(string tempPath)
    {
        EnsureInside(tempPath);
        TryDelete(tempPath);
    }

    public IReadOnlyList<CacheEntry> List()
    {
        if (!Directory.Exists(Root))
        {
            return [];
        }

        var entries = new List<CacheEntry>();
        foreach (var file in new DirectoryInfo(Root).EnumerateFiles("*" + Extension))
        {
            var key = Path.GetFileNameWithoutExtension(file.Name);
            if (ConversionRules.IsValidKey(key))
            {
                entries.Add(new CacheEntry(key, file.Length, file.LastWriteTimeUtc));
            }
        }

        return entries;
    }

    public void Delete(string key) => TryDelete(PathFor(key));

    public void Clear()
    {
        foreach (var entry in List())
        {
            Delete(entry.Key);
        }
    }

    public long FreeBytes()
    {
        try
        {
            Directory.CreateDirectory(Root);
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Root))!).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    public void CleanPartials()
    {
        if (!Directory.Exists(Root))
        {
            return;
        }

        foreach (var file in new DirectoryInfo(Root).EnumerateFiles("*" + PartialExtension))
        {
            TryDelete(file.FullName);
        }
    }

    private string PathFor(string key) => Resolve(key + Extension, requireKey: true);

    private string Resolve(string fileName, bool requireKey)
    {
        var stem = fileName.EndsWith(Extension, StringComparison.Ordinal)
            ? fileName[..^Extension.Length]
            : fileName[..fileName.LastIndexOf(PartialExtension, StringComparison.Ordinal)];
        var key = requireKey ? stem : stem[..Math.Min(stem.Length, stem.Length - 9)];
        if (!ConversionRules.IsValidKey(key))
        {
            throw new ArgumentException("Unexpected cache key.", nameof(fileName));
        }

        var root = Path.GetFullPath(Root) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, fileName));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The cache path must stay inside the cache folder.", nameof(fileName));
        }

        return full;
    }

    private void EnsureInside(string path)
    {
        var root = Path.GetFullPath(Root) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The cache path must stay inside the cache folder.", nameof(path));
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // In use or already gone; a later cleanup retries.
        }
        catch (UnauthorizedAccessException)
        {
            // Same.
        }
    }
}
