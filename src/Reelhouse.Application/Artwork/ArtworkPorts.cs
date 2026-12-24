using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Artwork;

/// <summary>An image problem with a message that is safe to show. Never includes raw responses or addresses.</summary>
public sealed class ArtworkException(string safeMessage) : Exception(safeMessage);

public sealed record DownloadedImage(byte[] Bytes, string ContentType);

/// <summary>Downloads a picture from the provider's image host. Implemented in Infrastructure.</summary>
public interface IImageSource
{
    /// <summary>Returns null when the picture does not exist. Throws ArtworkException for other failures.</summary>
    Task<DownloadedImage?> DownloadAsync(string providerPath, string size, CancellationToken cancellationToken);
}

/// <summary>Resizes a picture to a JPEG thumbnail. Implemented in Infrastructure.</summary>
public interface IThumbnailMaker
{
    byte[] MakeJpeg(byte[] image, int width);
}

/// <summary>The artwork folder, where only generated file names are used. Implemented in Infrastructure.</summary>
public interface IArtworkFolder
{
    Task<bool> ExistsAsync(string fileName, CancellationToken cancellationToken);

    Task<byte[]?> ReadAsync(string fileName, CancellationToken cancellationToken);

    Task WriteAsync(string fileName, byte[] bytes, CancellationToken cancellationToken);

    Task DeleteAsync(string fileName, CancellationToken cancellationToken);
}

/// <summary>Stored artwork records. Implemented in Infrastructure.</summary>
public interface IArtworkStore
{
    Task<IReadOnlyList<ArtworkRecord>> ListForMatchAsync(Guid metadataMatchId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ArtworkRecord>> ListForLibraryAsync(Guid libraryId, CancellationToken cancellationToken);

    Task SaveAsync(ArtworkRecord record, CancellationToken cancellationToken);

    Task RemoveAsync(ArtworkRecord record, CancellationToken cancellationToken);
}
