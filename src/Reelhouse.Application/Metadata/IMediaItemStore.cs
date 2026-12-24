using Reelhouse.Domain.Scanning;

namespace Reelhouse.Application.Metadata;

/// <summary>Reads the media file records of a library for the items page. Implemented in Infrastructure.</summary>
public interface IMediaItemStore
{
    Task<IReadOnlyList<MediaFile>> ListAsync(Guid libraryId, CancellationToken cancellationToken);

    Task<MediaFile?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken);
}
