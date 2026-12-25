namespace Reelhouse.Application.Playback.Live;

public enum VideoEncoderMode
{
    /// <summary>Use the graphics card when it works, otherwise the CPU.</summary>
    Auto,
    Gpu,
    Cpu,
}

/// <summary>What a live stream needs to know about a file. Resolved fresh for every start.</summary>
public sealed record LiveSource(
    Guid FileId,
    string FullPath,
    double DurationSeconds,
    int? VideoWidth,
    int AudioOrdinal,
    string FfmpegBinDirectory,
    VideoEncoderMode EncoderMode,
    bool CopyVideo = false);

public sealed record LiveStartResult(Guid? SessionId, string? Error)
{
    public static LiveStartResult Started(Guid id) => new(id, null);

    public static LiveStartResult Failed(string error) => new(null, error);
}

/// <summary>Resolves a file id to a live source, or a plain reason it cannot be streamed.</summary>
public interface ILiveSourceLookup
{
    /// <param name="copyVideo">True when the picture plays as it is and only the sound needs converting.</param>
    /// <param name="audioOrdinal">The audio track the viewer chose, or null for the default (English first). An unknown number falls back to the default.</param>
    Task<(LiveSource? Source, string? Error)> ResolveAsync(Guid fileId, bool copyVideo, int? audioOrdinal, CancellationToken cancellationToken);

    /// <summary>The audio tracks of a file, or null when they cannot be read.</summary>
    Task<IReadOnlyList<AudioTrack>?> ListAudioTracksAsync(Guid fileId, CancellationToken cancellationToken);
}

/// <summary>A running ffmpeg process that writes segments. Implemented in Infrastructure.</summary>
public interface ILiveJob
{
    bool HasExited { get; }

    /// <summary>True when the process ended on its own with a non-zero exit code (not because it was stopped).</summary>
    bool Failed { get; }

    /// <summary>Stops the process and everything it started, and waits briefly for it to end.</summary>
    void Stop();
}

public interface ILiveJobStarter
{
    /// <summary>Starts ffmpeg. Returns null when it could not be started.</summary>
    ILiveJob? Start(string binDirectory, IReadOnlyList<string> arguments);
}

/// <summary>The temporary folder of live segments. Paths are built from a session id and a number only.</summary>
public interface ILiveStorage
{
    /// <summary>Creates the folder for a session and returns its path.</summary>
    string Prepare(Guid sessionId);

    bool SegmentExists(Guid sessionId, int index);

    /// <summary>The playlist ffmpeg writes as it goes (used when the video is copied), or null when there is none yet.</summary>
    string? ReadPlaylist(Guid sessionId);

    string SegmentPath(Guid sessionId, int index);

    /// <summary>Removes finished segments below an index, to keep disk use small.</summary>
    void DeleteSegmentsBelow(Guid sessionId, int index);

    void DeleteSession(Guid sessionId);

    /// <summary>Removes everything, for example at startup.</summary>
    void WipeAll();
}
