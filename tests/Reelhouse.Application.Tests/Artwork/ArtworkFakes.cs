using Reelhouse.Application.Artwork;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Tests.Artwork;

internal sealed class FakeImages : IImageSource
{
    public int Downloads { get; private set; }

    public Func<string, string, DownloadedImage?> Respond { get; set; } = (_, _) => new DownloadedImage(new byte[] { 1, 2, 3 }, "image/jpeg");

    public Task<DownloadedImage?> DownloadAsync(string providerPath, string size, CancellationToken cancellationToken)
    {
        Downloads++;
        return Task.FromResult(Respond(providerPath, size));
    }
}

internal sealed class FakeThumbs : IThumbnailMaker
{
    public byte[] MakeJpeg(byte[] image, int width) => new byte[] { 9, (byte)width };
}

internal sealed class FakeFolder : IArtworkFolder
{
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    public Task<bool> ExistsAsync(string fileName, CancellationToken cancellationToken) =>
        Task.FromResult(Files.ContainsKey(fileName));

    public Task<byte[]?> ReadAsync(string fileName, CancellationToken cancellationToken) =>
        Task.FromResult(Files.TryGetValue(fileName, out var bytes) ? bytes : null);

    public Task WriteAsync(string fileName, byte[] bytes, CancellationToken cancellationToken)
    {
        Files[fileName] = bytes;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(string fileName, CancellationToken cancellationToken)
    {
        Files.Remove(fileName);
        return Task.CompletedTask;
    }
}

internal sealed class FakeArtStore : IArtworkStore
{
    public List<ArtworkRecord> Rows { get; } = new();

    public Task<IReadOnlyList<ArtworkRecord>> ListForMatchAsync(Guid metadataMatchId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArtworkRecord>>(Rows.Where(r => r.MetadataMatchId == metadataMatchId).ToList());

    public Task<IReadOnlyList<ArtworkRecord>> ListForLibraryAsync(Guid libraryId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArtworkRecord>>(Rows.ToList());

    public Task SaveAsync(ArtworkRecord record, CancellationToken cancellationToken)
    {
        if (!Rows.Contains(record))
        {
            Rows.Add(record);
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(ArtworkRecord record, CancellationToken cancellationToken)
    {
        Rows.Remove(record);
        return Task.CompletedTask;
    }
}
