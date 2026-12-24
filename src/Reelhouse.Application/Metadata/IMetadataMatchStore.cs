using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Metadata;

/// <summary>Confirmed matches by media file. Implemented in Infrastructure.</summary>
public interface IMetadataMatchStore
{
    Task<MetadataMatch?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken);

    Task<IReadOnlyList<MetadataMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken);

    Task SaveAsync(MetadataMatch match, CancellationToken cancellationToken);

    Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken);
}
