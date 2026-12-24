using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Metadata;

/// <summary>Confirmed TV show matches by library and show key. Implemented in Infrastructure.</summary>
public interface IShowMatchStore
{
    Task<IReadOnlyList<ShowMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken);

    Task<ShowMatch?> FindAsync(Guid libraryId, string showKey, CancellationToken cancellationToken);

    Task SaveAsync(ShowMatch match, CancellationToken cancellationToken);

    Task<bool> RemoveAsync(Guid showMatchId, CancellationToken cancellationToken);
}
