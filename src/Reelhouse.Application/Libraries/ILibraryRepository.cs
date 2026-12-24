using Reelhouse.Domain.Libraries;

namespace Reelhouse.Application.Libraries;

public interface ILibraryRepository
{
    Task<IReadOnlyList<MediaLibrary>> ListAsync(CancellationToken cancellationToken);

    Task AddAsync(MediaLibrary library, CancellationToken cancellationToken);

    /// <summary>Deletes the library record only. Never touches files.</summary>
    Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken);
}
