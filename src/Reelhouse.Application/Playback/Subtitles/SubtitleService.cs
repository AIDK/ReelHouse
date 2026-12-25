using System.Text.RegularExpressions;
using Reelhouse.Application.Playback.Live;

namespace Reelhouse.Application.Playback.Subtitles;

/// <summary>One subtitle choice on the watch page. The id names it in the request; it never contains a path.</summary>
public sealed record SubtitleTrack(string Id, string Label, string? Language);

/// <summary>A subtitle file next to the video.</summary>
public sealed record SidecarFile(SidecarName Name, string FullPath);

/// <summary>Everything found for one video: the files beside it and the text streams inside it.</summary>
public sealed record SubtitleSet(string VideoPath, string? FfmpegBinDirectory, IReadOnlyList<SidecarFile> Sidecars, IReadOnlyList<EmbeddedSubtitle> Embedded);

/// <summary>Finds a video's subtitles. Implemented in Infrastructure; the video must be present and inside its library.</summary>
public interface ISubtitleSource
{
    Task<SubtitleSet?> FindAsync(Guid fileId, CancellationToken cancellationToken);
}

/// <summary>Reads a subtitle file, or null when it is missing, a link, or larger than the limit.</summary>
public interface ISubtitleFiles
{
    byte[]? Read(string fullPath, int maxBytes);
}

/// <summary>Converts a subtitle stream or file to WebVTT with FFmpeg, or returns null when that fails.</summary>
public interface ISubtitleConverter
{
    /// <param name="subtitleOrdinal">The subtitle stream to extract from a video, or null to convert a whole subtitle file.</param>
    Task<string?> ToVttAsync(string binDirectory, string inputPath, int? subtitleOrdinal, CancellationToken cancellationToken);
}

/// <summary>Lists a video's subtitle choices and serves one of them as WebVTT.</summary>
public sealed partial class SubtitleService(ISubtitleSource source, ISubtitleFiles files, ISubtitleConverter converter)
{
    public const int MaxTracks = 40;

    private sealed record Entry(SubtitleTrack Track, SidecarFile? Sidecar, EmbeddedSubtitle? Embedded);

    public async Task<IReadOnlyList<SubtitleTrack>> ListAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var set = await source.FindAsync(fileId, cancellationToken);
        return set is null ? [] : Build(set).Select(e => e.Track).ToList();
    }

    /// <summary>The track as WebVTT text, or null when the id is not one of this file's tracks or conversion failed.</summary>
    public async Task<string?> GetVttAsync(Guid fileId, string trackId, CancellationToken cancellationToken)
    {
        if (!TrackIdPattern().IsMatch(trackId))
        {
            return null;
        }

        var set = await source.FindAsync(fileId, cancellationToken);
        var entry = set is null ? null : Build(set).FirstOrDefault(e => e.Track.Id == trackId);
        if (set is null || entry is null)
        {
            return null;
        }

        if (entry.Embedded is { } embedded)
        {
            return string.IsNullOrWhiteSpace(set.FfmpegBinDirectory)
                ? null
                : await converter.ToVttAsync(set.FfmpegBinDirectory, set.VideoPath, embedded.Ordinal, cancellationToken);
        }

        var sidecar = entry.Sidecar!;
        switch (sidecar.Name.Extension)
        {
            case ".srt" or ".vtt":
                var bytes = files.Read(sidecar.FullPath, SubtitleText.MaxBytes);
                if (bytes is null)
                {
                    return null;
                }

                var text = SubtitleText.Decode(bytes);
                return sidecar.Name.Extension == ".srt" ? SubtitleText.SrtToVtt(text) : SubtitleText.NormaliseVtt(text);
            default:
                return string.IsNullOrWhiteSpace(set.FfmpegBinDirectory)
                    ? null
                    : await converter.ToVttAsync(set.FfmpegBinDirectory, sidecar.FullPath, null, cancellationToken);
        }
    }

    // Ids are positions in a fixed order, so the list and a later request agree: files sorted by name, then streams in file order.
    private static List<Entry> Build(SubtitleSet set)
    {
        var raw = new List<(string Id, string Label, string? Language, SidecarFile? Sidecar, EmbeddedSubtitle? Embedded)>();

        var sidecars = set.Sidecars.OrderBy(s => s.Name.FileName, StringComparer.OrdinalIgnoreCase).Take(MaxTracks).ToList();
        for (var i = 0; i < sidecars.Count; i++)
        {
            var name = sidecars[i].Name;
            raw.Add(($"s{i}", SubtitleNames.Label(name.Language, null, name.Forced, name.Sdh), name.Language, sidecars[i], null));
        }

        foreach (var stream in set.Embedded.Where(e => SubtitleNames.IsTextCodec(e.Codec)).Take(MaxTracks))
        {
            raw.Add(($"e{stream.Ordinal}", SubtitleNames.Label(stream.Language, stream.Title, stream.Forced, sdh: false), stream.Language, null, stream));
        }

        // English first, then by label; equal labels get a number so the menu is never ambiguous.
        var ordered = raw
            .OrderBy(r => AudioTrackSelector.IsEnglish(r.Language) ? 0 : 1)
            .ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Id, StringComparer.Ordinal)
            .ToList();

        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<Entry>(ordered.Count);
        foreach (var item in ordered)
        {
            seen[item.Label] = seen.GetValueOrDefault(item.Label) + 1;
            var label = seen[item.Label] == 1 ? item.Label : $"{item.Label} ({seen[item.Label]})";
            entries.Add(new Entry(new SubtitleTrack(item.Id, label, item.Language), item.Sidecar, item.Embedded));
        }

        return entries;
    }

    [GeneratedRegex(@"^[se][0-9]{1,3}\z")]
    private static partial Regex TrackIdPattern();
}
