using Reelhouse.Application.Libraries;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Scanning;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;

namespace Reelhouse.Application.Playback;

/// <summary>Where to read a file from. Never sent to a browser.</summary>
public sealed record PlaybackSource(string FullPath, string ContentType);

/// <summary>What the watch page shows. No file paths.</summary>
public sealed record PlaybackInfo(
    Guid FileId,
    string Title,
    string? Subtitle,
    string? Warning,
    string BackHref,
    double? DurationSeconds,
    string? AudioCodec = null,
    int AudioStreamCount = 0,
    string? Container = null,
    string? VideoCodec = null,
    Guid? PosterMatchId = null);

/// <summary>
/// Resolves a file id to something playable. The id is the only thing a browser supplies: the path comes
/// from the library, and must still be inside the library folder and marked present.
/// </summary>
public sealed class PlaybackService(
    IMediaItemStore items,
    ILibraryRepository libraries,
    IMetadataMatchStore matches,
    IMetadataOverrideStore corrections,
    IShowMatchStore shows,
    IEpisodeInfoStore? episodeInfo = null) : Progress.IPlaybackInfoLookup
{
    public async Task<PlaybackSource?> ResolveSourceAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var resolved = await FindAsync(fileId, cancellationToken);
        return resolved is null ? null : new PlaybackSource(resolved.Value.File.Path, ContentTypeFor(resolved.Value.File.Path));
    }

    public async Task<PlaybackInfo?> GetInfoAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var resolved = await FindAsync(fileId, cancellationToken);
        if (resolved is null)
        {
            return null;
        }

        var (file, library) = resolved.Value;
        var relative = Path.GetRelativePath(library.RootPath, file.Path);
        var warning = PlaybackHint.For(file.Container, file.VideoCodec, file.AudioCodec, file.AudioStreamCount);

        if (library.Kind == LibraryKind.Movies)
        {
            var match = await matches.FindAsync(file.Id, cancellationToken);
            var parsed = FilenameParser.Parse(relative, isTvLibrary: false);
            var title = match is null ? Fallback(parsed.Title, relative) : match.Title;
            var year = match is null ? parsed.Year : match.Year;
            return new PlaybackInfo(
                file.Id,
                year is null ? title : $"{title} ({year})",
                null,
                warning,
                match is null ? "/movies" : $"/movies/{match.Id}",
                file.DurationSeconds,
                file.AudioCodec,
                file.AudioStreamCount,
                file.Container,
                file.VideoCodec,
                match?.Id);
        }

        var episode = FilenameParser.Parse(relative, isTvLibrary: true);
        var correction = await corrections.FindAsync(file.Id, cancellationToken);
        var showTitle = string.IsNullOrWhiteSpace(correction?.Title) ? episode.Title : correction!.Title!.Trim();
        var season = correction?.Season ?? episode.Season;
        var number = correction?.Episode ?? episode.Episode;

        var show = await shows.FindAsync(library.Id, ShowMatch.NormalizeKey(showTitle), cancellationToken);
        var details = episodeInfo is not null && show is not null && season is int seasonNumber && number is int episodeNumber
            ? await episodeInfo.FindAsync(show.Id, seasonNumber, episodeNumber, cancellationToken)
            : null;
        var label = EpisodeLabel(season, number, details?.Title ?? episode.EpisodeTitle);
        return new PlaybackInfo(
            file.Id,
            show?.Title ?? Fallback(showTitle, relative),
            label,
            warning,
            show is null ? "/shows" : $"/shows/{show.Id}",
            file.DurationSeconds,
            file.AudioCodec,
            file.AudioStreamCount,
            file.Container,
            file.VideoCodec,
            show?.Id);
    }

    internal static string ContentTypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp4" or ".m4v" => "video/mp4",
        ".webm" => "video/webm",
        ".mkv" => "video/x-matroska",
        ".mov" => "video/quicktime",
        ".avi" => "video/x-msvideo",
        ".ts" or ".m2ts" => "video/mp2t",
        ".wmv" => "video/x-ms-wmv",
        _ => "application/octet-stream",
    };

    private static string Fallback(string title, string relativePath) =>
        string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(relativePath) : title;

    private static string? EpisodeLabel(int? season, int? episode, string? title)
    {
        var numbers = season is not null && episode is not null
            ? $"S{season:00}E{episode:00}"
            : episode is not null ? $"Episode {episode}" : null;

        return (numbers, string.IsNullOrWhiteSpace(title) ? null : title) switch
        {
            (null, null) => null,
            (var n, null) => n,
            (null, var t) => t,
            (var n, var t) => $"{n} - {t}",
        };
    }

    private async Task<(MediaFile File, MediaLibrary Library)?> FindAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var file = await items.FindAsync(fileId, cancellationToken);
        if (file is null || file.Status != FileStatus.Present)
        {
            return null;
        }

        var library = (await libraries.ListAsync(cancellationToken)).FirstOrDefault(l => l.Id == file.LibraryId);
        if (library is null || !PathRules.IsWithinRoot(library.RootPath, file.Path))
        {
            return null;
        }

        return (file, library);
    }
}
