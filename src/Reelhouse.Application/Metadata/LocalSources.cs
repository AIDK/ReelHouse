using Reelhouse.Domain.Metadata;

namespace Reelhouse.Application.Metadata;

/// <summary>Reads NFO files stored next to the media, only inside the library folder. Implemented in Infrastructure.</summary>
public interface ILocalMetadataSource
{
    /// <summary>The NFO of a movie file: "name.nfo" beside it, or "movie.nfo" in its folder.</summary>
    Task<LocalMetadata?> ReadMovieAsync(string libraryRoot, string mediaPath, CancellationToken cancellationToken);

    /// <summary>The show-level "tvshow.nfo", looked for in the episode's folder and the folders above it (never the library folder itself).</summary>
    Task<LocalMetadata?> ReadShowAsync(string libraryRoot, string mediaPath, CancellationToken cancellationToken);
}

/// <summary>Reads picture files stored next to the media (poster.jpg, folder.jpg, fanart.jpg and similar). Implemented in Infrastructure.</summary>
public interface ILocalArtworkSource
{
    /// <summary>The picture's bytes, or null when there is none, it is too large, or it is not safe to read.</summary>
    Task<byte[]?> ReadAsync(string libraryRoot, string mediaPath, ArtworkKind kind, bool isShow, CancellationToken cancellationToken);
}
