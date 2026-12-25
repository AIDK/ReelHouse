using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Infrastructure.Metadata;

/// <summary>
/// Finds a poster or backdrop stored next to the media (poster.jpg, folder.jpg, name-poster.jpg, fanart.jpg and
/// similar). Only files inside the library folder are read; links, oversized files and anything unreadable are
/// skipped. The file is only read, never changed.
/// </summary>
public sealed class LocalArtworkReader : ILocalArtworkSource
{
    public const long MaxFileBytes = 10 * 1024 * 1024;

    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png"];
    private static readonly string[] PosterNames = ["poster", "folder", "cover"];
    private static readonly string[] BackdropNames = ["fanart", "backdrop", "background"];

    public async Task<byte[]?> ReadAsync(string libraryRoot, string mediaPath, ArtworkKind kind, bool isShow, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(libraryRoot) || string.IsNullOrWhiteSpace(mediaPath)
            || !Path.IsPathFullyQualified(libraryRoot) || !Path.IsPathFullyQualified(mediaPath))
        {
            return null;
        }

        var root = PathRules.Normalize(libraryRoot);
        var media = PathRules.Normalize(mediaPath);
        var names = kind == ArtworkKind.Poster ? PosterNames : BackdropNames;
        var suffix = kind == ArtworkKind.Poster ? "-poster" : "-fanart";
        var stem = Path.GetFileNameWithoutExtension(media);

        foreach (var folder in Folders(root, media, isShow))
        {
            var candidates = new List<string>();
            if (!isShow)
            {
                candidates.AddRange(Extensions.Select(e => stem + suffix + e));
            }

            candidates.AddRange(names.SelectMany(n => Extensions.Select(e => n + e)));
            foreach (var name in candidates)
            {
                var bytes = await TryReadAsync(root, Path.Combine(folder, name), cancellationToken);
                if (bytes is not null)
                {
                    return bytes;
                }
            }
        }

        return null;
    }

    /// <summary>A movie uses its own folder. A show uses the episode's folder and the ones above it, never the library folder.</summary>
    private static IEnumerable<string> Folders(string root, string media, bool isShow)
    {
        var folder = Path.GetDirectoryName(media);
        while (folder is not null && !string.Equals(folder, root, StringComparison.OrdinalIgnoreCase) && PathRules.IsSameOrInside(folder, root))
        {
            yield return folder;
            if (!isShow)
            {
                yield break;
            }

            folder = Path.GetDirectoryName(folder);
        }
    }

    private static async Task<byte[]?> TryReadAsync(string root, string path, CancellationToken cancellationToken)
    {
        try
        {
            var full = PathRules.Normalize(path);
            if (!PathRules.IsSameOrInside(full, root) || !File.Exists(full))
            {
                return null;
            }

            var info = new FileInfo(full);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length is <= 0 or > MaxFileBytes)
            {
                return null;
            }

            return await File.ReadAllBytesAsync(full, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
