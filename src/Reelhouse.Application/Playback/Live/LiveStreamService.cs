namespace Reelhouse.Application.Playback.Live;

/// <summary>
/// Streams a file to a browser while ffmpeg converts it. Each viewer gets a session with its own temporary folder.
/// The playlist lists every segment up front so the player can seek anywhere; when a segment that does not exist
/// is asked for, ffmpeg is (re)started at that point. Original files are only read.
/// </summary>
public sealed class LiveStreamService(
    ILiveSourceLookup lookup,
    ILiveJobStarter starter,
    ILiveStorage storage,
    TimeProvider time)
{
    public const int MaxSessions = 2;

    /// <summary>A job is stopped when it is this many segments ahead of what the player has asked for.</summary>
    public const int MaxAhead = 40;

    /// <summary>Segments this far behind the player are deleted.</summary>
    public const int KeepBehind = 30;

    /// <summary>A segment this close beyond a running job's progress is waited for rather than restarting ffmpeg.</summary>
    public const int ReachWindow = 4;

    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan SegmentWait = TimeSpan.FromSeconds(30);

    public const string NotAvailableMessage = "This video could not be streamed.";

    private readonly Dictionary<Guid, Session> _sessions = [];
    private readonly object _gate = new();
    private bool _gpuBroken;

    private sealed class Session(Guid id, LiveSource source, DateTime now)
    {
        public Guid Id { get; } = id;

        public LiveSource Source { get; } = source;

        public DateTime LastAccessUtc { get; set; } = now;

        public int LastRequested { get; set; }

        public ActiveJob? Job { get; set; }

        /// <summary>Set when ffmpeg failed and nothing else can be tried.</summary>
        public bool Broken { get; set; }
    }

    private enum Reach
    {
        Yes,
        Restart,
        Broken,
    }

    private sealed record ActiveJob(ILiveJob Process, int StartSegment, bool Gpu);

    public int SessionCount
    {
        get
        {
            lock (_gate)
            {
                return _sessions.Count;
            }
        }
    }

    /// <summary>The menu of audio tracks for a file, or null when it has fewer than two (or they cannot be read).</summary>
    public async Task<AudioTrackMenu?> GetAudioMenuAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var tracks = await lookup.ListAudioTracksAsync(fileId, cancellationToken);
        return tracks is null ? null : AudioTrackLabels.BuildMenu(tracks);
    }

    /// <param name="copyVideo">True when the picture plays as it is, so only the sound is converted.</param>
    /// <param name="audioOrdinal">The audio track to use, or null for the default.</param>
    /// <param name="startSeconds">Where to begin when the picture is converted (the player's position after a track switch).</param>
    public async Task<LiveStartResult> StartAsync(
        Guid fileId,
        bool copyVideo,
        CancellationToken cancellationToken,
        int? audioOrdinal = null,
        double startSeconds = 0)
    {
        var (source, error) = await lookup.ResolveAsync(fileId, copyVideo, audioOrdinal, cancellationToken);
        if (source is null)
        {
            return LiveStartResult.Failed(error ?? NotAvailableMessage);
        }

        Session session;
        List<Session> evicted = [];
        lock (_gate)
        {
            while (_sessions.Count >= MaxSessions)
            {
                var oldest = _sessions.Values.OrderBy(s => s.LastAccessUtc).First();
                _sessions.Remove(oldest.Id);
                evicted.Add(oldest);
            }

            session = new Session(Guid.NewGuid(), source, Now()) { LastRequested = StartSegmentFor(source, startSeconds) };
            _sessions[session.Id] = session;
        }

        foreach (var old in evicted)
        {
            Dispose(old);
        }

        storage.Prepare(session.Id);
        lock (_gate)
        {
            if (!StartJob(session, session.LastRequested))
            {
                _sessions.Remove(session.Id);
                storage.DeleteSession(session.Id);
                return LiveStartResult.Failed(NotAvailableMessage);
            }
        }

        return LiveStartResult.Started(session.Id);
    }

    /// <summary>
    /// The playlist for a session, or null when it is unknown or ended. When the video is copied, ffmpeg writes the
    /// playlist as it goes, so this waits briefly for the first segment.
    /// </summary>
    public async Task<string?> GetPlaylistAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        bool copy;
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out var session))
            {
                return null;
            }

            copy = session.Source.CopyVideo;
        }

        if (!copy)
        {
            return GetPlaylist(sessionId);
        }

        var deadline = time.GetUtcNow() + SegmentWait;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            bool finished;
            lock (_gate)
            {
                if (!_sessions.TryGetValue(sessionId, out var session))
                {
                    return null;
                }

                session.LastAccessUtc = Now();
                finished = session.Job is null || session.Job.Process.HasExited;
            }

            var text = storage.ReadPlaylist(sessionId);
            var playlist = text is null ? null : LivePlan.SanitizeEventPlaylist(text, i => storage.SegmentExists(sessionId, i));
            if (playlist is not null)
            {
                return playlist;
            }

            if (finished || time.GetUtcNow() > deadline)
            {
                return null;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    /// <summary>The playlist of a session that converts the picture (a full list, so the player can seek anywhere).</summary>
    public string? GetPlaylist(Guid sessionId)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out var session))
            {
                return null;
            }

            session.LastAccessUtc = Now();
            return LivePlan.BuildPlaylist(session.Source.DurationSeconds);
        }
    }

    /// <summary>The path of a finished segment, waiting for ffmpeg when needed. Null when it cannot be produced.</summary>
    public async Task<string?> GetSegmentPathAsync(Guid sessionId, int index, CancellationToken cancellationToken)
    {
        int count;
        lock (_gate)
        {
            if (!_sessions.TryGetValue(sessionId, out var session))
            {
                return null;
            }

            // When the video is copied the number of segments is not known up front.
            count = session.Source.CopyVideo ? int.MaxValue : LivePlan.SegmentCount(session.Source.DurationSeconds);
            if (index < 0 || index >= count)
            {
                return null;
            }

            session.LastAccessUtc = Now();
            session.LastRequested = index;
        }

        var deadline = time.GetUtcNow() + SegmentWait;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (storage.SegmentExists(sessionId, index))
            {
                return storage.SegmentPath(sessionId, index);
            }

            lock (_gate)
            {
                if (!_sessions.TryGetValue(sessionId, out var session))
                {
                    return null;
                }

                if (session.Source.CopyVideo)
                {
                    // Segments come in order and ffmpeg is never restarted: wait while it runs, refuse once it has ended.
                    var running = session.Job is { } copyJob && !copyJob.Process.HasExited;
                    if (!running)
                    {
                        return storage.SegmentExists(sessionId, index) ? storage.SegmentPath(sessionId, index) : null;
                    }
                }
                else
                {
                    switch (CheckJob(session, index, count))
                    {
                        case Reach.Broken:
                            return null;
                        case Reach.Restart:
                            if (!StartJob(session, index))
                            {
                                return null;
                            }

                            break;
                    }
                }
            }

            if (time.GetUtcNow() > deadline)
            {
                return null;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    public void Stop(Guid sessionId)
    {
        Session? session;
        lock (_gate)
        {
            if (!_sessions.Remove(sessionId, out session))
            {
                return;
            }
        }

        Dispose(session);
    }

    /// <summary>Called regularly: ends idle sessions, stops jobs that run far ahead, and trims old segments.</summary>
    public void Maintain()
    {
        var expired = new List<Session>();
        lock (_gate)
        {
            var now = Now();
            foreach (var session in _sessions.Values.ToList())
            {
                if (now - session.LastAccessUtc > IdleTimeout)
                {
                    _sessions.Remove(session.Id);
                    expired.Add(session);
                    continue;
                }

                if (session.Source.CopyVideo)
                {
                    continue; // a copy job runs to the end and keeps every segment so the player can seek back
                }

                var job = session.Job;
                if (job is not null && !job.Process.HasExited)
                {
                    var count = LivePlan.SegmentCount(session.Source.DurationSeconds);
                    var produced = LivePlan.ProducedThrough(job.StartSegment, count, i => storage.SegmentExists(session.Id, i));
                    if (produced - session.LastRequested > MaxAhead)
                    {
                        job.Process.Stop();
                    }
                }

                storage.DeleteSegmentsBelow(session.Id, session.LastRequested - KeepBehind);
            }
        }

        foreach (var session in expired)
        {
            Dispose(session);
        }
    }

    /// <summary>Stops everything and removes all temporary files. Used when the app stops.</summary>
    public void Shutdown()
    {
        List<Session> all;
        lock (_gate)
        {
            all = [.. _sessions.Values];
            _sessions.Clear();
        }

        foreach (var session in all)
        {
            Dispose(session);
        }

        storage.WipeAll();
    }

    /// <summary>The segment to begin at: the one containing the start position, when the picture is converted.</summary>
    private static int StartSegmentFor(LiveSource source, double startSeconds)
    {
        if (source.CopyVideo || startSeconds <= 0 || double.IsNaN(startSeconds))
        {
            return 0;
        }

        var last = Math.Max(LivePlan.SegmentCount(source.DurationSeconds) - 1, 0);
        return Math.Clamp((int)(startSeconds / LivePlan.SegmentSeconds), 0, last);
    }

    // Called with the lock held.
    private Reach CheckJob(Session session, int index, int count)
    {
        if (session.Broken)
        {
            return Reach.Broken;
        }

        var job = session.Job;
        if (job is null)
        {
            return Reach.Restart;
        }

        if (job.Process.HasExited)
        {
            if (!job.Process.Failed)
            {
                return Reach.Restart; // finished, or stopped on purpose
            }

            if (job.Gpu && session.Source.EncoderMode == VideoEncoderMode.Auto)
            {
                _gpuBroken = true; // the graphics card path does not work here; use the CPU from now on
                return Reach.Restart;
            }

            session.Broken = true;
            return Reach.Broken;
        }

        if (index < job.StartSegment)
        {
            return Reach.Restart;
        }

        var produced = LivePlan.ProducedThrough(job.StartSegment, count, i => storage.SegmentExists(session.Id, i));
        return index <= produced + 1 + ReachWindow ? Reach.Yes : Reach.Restart;
    }

    // Called with the lock held.
    private bool StartJob(Session session, int startSegment)
    {
        session.Job?.Process.Stop();
        session.Job = null;

        var mode = session.Source.EncoderMode;
        var useGpu = !session.Source.CopyVideo
            && (mode == VideoEncoderMode.Gpu || (mode == VideoEncoderMode.Auto && !_gpuBroken));
        var folder = storage.Prepare(session.Id);
        var arguments = session.Source.CopyVideo
            ? LivePlan.BuildRemuxArguments(session.Source.FullPath, folder, session.Source)
            : LivePlan.BuildArguments(session.Source.FullPath, folder, startSegment, session.Source, useGpu);
        var process = starter.Start(session.Source.FfmpegBinDirectory, arguments);
        if (process is null)
        {
            return false;
        }

        session.Job = new ActiveJob(process, startSegment, useGpu);
        return true;
    }

    private void Dispose(Session session)
    {
        session.Job?.Process.Stop();
        session.Job = null;
        storage.DeleteSession(session.Id);
    }

    private DateTime Now() => time.GetUtcNow().UtcDateTime;
}
