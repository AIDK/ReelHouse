using Microsoft.Extensions.Options;
using Reelhouse.Application.Artwork;
using Reelhouse.Application.Configuration;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Infrastructure.Artwork;

/// <summary>
/// Stores thumbnails in the data folder, under artwork, never beside media files. Only generated file names
/// are accepted, and every path is checked to stay inside the folder.
/// </summary>
internal sealed class ArtworkFolder(IOptions<ReelhouseOptions> options) : IArtworkFolder
{
    private string Root => Path.Combine(options.Value.ResolveDataFolder(), "artwork");

    public Task<bool> ExistsAsync(string fileName, CancellationToken cancellationToken) =>
        Task.FromResult(File.Exists(Resolve(fileName)));

    public async Task<byte[]?> ReadAsync(string fileName, CancellationToken cancellationToken)
    {
        var path = Resolve(fileName);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
    }

    public async Task WriteAsync(string fileName, byte[] bytes, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Root);
        await File.WriteAllBytesAsync(Resolve(fileName), bytes, cancellationToken);
    }

    public Task DeleteAsync(string fileName, CancellationToken cancellationToken)
    {
        var path = Resolve(fileName);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string Resolve(string fileName)
    {
        if (!ArtworkRecord.IsValidFileName(fileName) && !IsCandidateName(fileName) && !FallbackArtwork.IsValidFileName(fileName))
        {
            throw new ArgumentException("Unexpected artwork file name.", nameof(fileName));
        }

        var root = Path.GetFullPath(Root) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, fileName));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Artwork must stay inside the artwork folder.", nameof(fileName));
        }

        return full;
    }

    private static bool IsCandidateName(string fileName) =>
        fileName.Length == 36 && fileName.EndsWith(".jpg", StringComparison.Ordinal)
        && fileName[..32].All(char.IsAsciiHexDigitLower);
}
