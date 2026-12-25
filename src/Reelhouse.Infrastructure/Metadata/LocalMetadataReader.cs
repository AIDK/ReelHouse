using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;

namespace Reelhouse.Infrastructure.Metadata;

/// <summary>
/// Finds and reads NFO files next to media, only inside the library folder. Reparse points and oversized files
/// are skipped. A folder-level movie.nfo is used only for movies; tvshow.nfo only for shows.
/// </summary>
public sealed class LocalMetadataReader : ILocalMetadataSource
{
    private const long MaxFileBytes = NfoReader.MaxCharacters;

    public Task<LocalMetadata?> ReadMovieAsync(string libraryRoot, string mediaPath, CancellationToken cancellationToken) =>
        ReadForFileAsync(libraryRoot, mediaPath, includeFolderNfo: true, cancellationToken);

    public async Task<LocalMetadata?> ReadShowAsync(string libraryRoot, string mediaPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(mediaPath);

        if (!Path.IsPathFullyQualified(libraryRoot) || !Path.IsPathFullyQualified(mediaPath))
        {
            return null;
        }

        var root = PathRules.Normalize(libraryRoot);
        var folder = Path.GetDirectoryName(PathRules.Normalize(mediaPath));

        // The episode's folder and the ones above it, but never the library folder itself: a tvshow.nfo there would
        // describe every show.
        while (folder is not null && !string.Equals(folder, root, StringComparison.OrdinalIgnoreCase) && PathRules.IsSameOrInside(folder, root))
        {
            var parsed = await ReadFileAsync(Path.Combine(folder, "tvshow.nfo"), cancellationToken);
            if (parsed is not null)
            {
                return parsed;
            }

            folder = Path.GetDirectoryName(folder);
        }

        return null;
    }

    public static async Task<LocalMetadata?> ReadForFileAsync(string libraryRoot, string mediaPath, bool includeFolderNfo, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(mediaPath);

        var root = Path.GetFullPath(libraryRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var media = Path.GetFullPath(mediaPath);
        var folder = Path.GetDirectoryName(media) ?? string.Empty;

        var candidates = new List<string> { Path.ChangeExtension(media, ".nfo") };
        if (includeFolderNfo)
        {
            candidates.Add(Path.Combine(folder, "movie.nfo"));
        }

        foreach (var candidate in candidates)
        {
            if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var parsed = await ReadFileAsync(candidate, cancellationToken);
            if (parsed is not null)
            {
                return parsed;
            }
        }

        return null;
    }

    private static async Task<LocalMetadata?> ReadFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var info = new FileInfo(path);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > MaxFileBytes)
            {
                return null;
            }

            return NfoReader.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
