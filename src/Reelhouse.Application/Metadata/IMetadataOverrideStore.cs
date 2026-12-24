using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Metadata;

/// <summary>Manual corrections by media file. Implemented in Infrastructure.</summary>
public interface IMetadataOverrideStore
{
    Task<MetadataOverride?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken);

    Task SaveAsync(MetadataOverride metadataOverride, CancellationToken cancellationToken);
}
