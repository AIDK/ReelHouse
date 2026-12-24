using System.IO;
using Reelhouse.Application.Metadata;

namespace Reelhouse.Infrastructure.Metadata;

/// <summary>
/// Finds and reads the NFO file for a media file, only inside the library folder. Reparse points and
/// oversized files are skipped. A folder-level movie.nfo is used only for movie libraries.
/// </summary>
public sealed class LocalMetadataReader
{
    private const long MaxFileBytes = NfoReader.MaxCharacters;

    public async Task<LocalMetadata?> ReadForFileAsync(string libraryRoot, string mediaPath, bool includeFolderNfo, CancellationToken cancellationToken)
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
            if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(candidate))
            {
                continue;
            }

            var info = new FileInfo(candidate);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > MaxFileBytes)
            {
                continue;
            }

            var parsed = NfoReader.Parse(await File.ReadAllTextAsync(candidate, cancellationToken));
            if (parsed is not null)
            {
                return parsed;
            }
        }

        return null;
    }
}
