using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;

namespace Reelhouse.Application.Playback;

/// <summary>Finds the episode that follows the one being watched. Movies have none.</summary>
public sealed class NextEpisodeService(IMediaItemStore items, ILibraryRepository libraries, ShowService shows)
{
    public async Task<Guid?> FindAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var file = await items.FindAsync(fileId, cancellationToken);
        if (file is null)
        {
            return null;
        }

        var library = (await libraries.ListAsync(cancellationToken)).FirstOrDefault(l => l.Id == file.LibraryId);
        if (library is null || library.Kind != LibraryKind.TvShows)
        {
            return null;
        }

        return await shows.FindNextEpisodeAsync(library, fileId, cancellationToken);
    }
}
