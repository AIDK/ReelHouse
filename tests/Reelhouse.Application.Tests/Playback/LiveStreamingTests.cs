using Reelhouse.Application.Playback;
using Reelhouse.Application.Playback.Live;
using Xunit;

namespace Reelhouse.Application.Tests.Playback;

public sealed class LivePlanTests
{
    private static LiveSource Source(int? width = 1920, int audio = 0) =>
        new(Guid.NewGuid(), "media/movie.mkv", 100, width, audio, "bin", VideoEncoderMode.Auto);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(6, 1)]
    [InlineData(6.5, 2)]
    [InlineData(5583, 931)]
    public void SegmentCount_RoundsUp(double seconds, int expected)
    {
        Assert.Equal(expected, LivePlan.SegmentCount(seconds));
    }

    [Fact]
    public void Playlist_ListsEverySegment_AndEnds()
    {
        var playlist = LivePlan.BuildPlaylist(13.5);

        Assert.StartsWith("#EXTM3U", playlist);
        Assert.Contains("#EXT-X-PLAYLIST-TYPE:VOD", playlist);
        Assert.Contains("seg-00000.ts", playlist);
        Assert.Contains("seg-00001.ts", playlist);
        Assert.Contains("seg-00002.ts", playlist);
        Assert.DoesNotContain("seg-00003.ts", playlist);
        Assert.Contains("#EXTINF:1.500,", playlist);
        Assert.Contains("#EXTINF:6.000,", playlist);
        Assert.EndsWith("#EXT-X-ENDLIST\n", playlist);
    }

    [Theory]
    [InlineData("seg-00012.ts", true, 12)]
    [InlineData("seg-00000.ts", true, 0)]
    [InlineData("seg-1.ts", false, 0)]
    [InlineData("seg-000012.ts", false, 0)]
    [InlineData("../seg-00001.ts", false, 0)]
    [InlineData("seg-00001.ts/", false, 0)]
    [InlineData("seg-00001.mp4", false, 0)]
    [InlineData("job-0.m3u8", false, 0)]
    [InlineData("", false, 0)]
    public void SegmentNames_AreStrictNumbers(string name, bool valid, int index)
    {
        Assert.Equal(valid, LivePlan.TryParseSegmentName(name, out var parsed));
        if (valid)
        {
            Assert.Equal(index, parsed);
        }
    }

    [Fact]
    public void Arguments_FirstJob_StartAtZero_WithoutSeek()
    {
        var args = LivePlan.BuildArguments("in.mkv", "out", 0, Source(), useGpu: false);

        Assert.DoesNotContain("-ss", args);
        Assert.Equal("0", args[args.ToList().IndexOf("-start_number") + 1]);
        Assert.Equal("0", args[args.ToList().IndexOf("-output_ts_offset") + 1]);
        Assert.Equal("libx264", args[args.ToList().IndexOf("-c:v") + 1]);
        Assert.Equal("in.mkv", args[args.ToList().IndexOf("-i") + 1]);
    }

    [Fact]
    public void Arguments_AfterASeek_ContinueSegmentNumbersAndTimestamps()
    {
        var args = LivePlan.BuildArguments("in.mkv", "out", 10, Source(), useGpu: false).ToList();

        Assert.Equal("60", args[args.IndexOf("-ss") + 1]);
        Assert.True(args.IndexOf("-ss") < args.IndexOf("-i"), "the seek must come before the input");
        Assert.Equal("10", args[args.IndexOf("-start_number") + 1]);
        Assert.Equal("60", args[args.IndexOf("-output_ts_offset") + 1]);
        Assert.Contains("expr:gte(t,n_forced*6)", args);
    }

    [Fact]
    public void Arguments_Gpu_UsesNvencAndHardwareDecoding_Cpu_DoesNot()
    {
        var gpu = LivePlan.BuildArguments("in.mkv", "out", 0, Source(), useGpu: true).ToList();
        var cpu = LivePlan.BuildArguments("in.mkv", "out", 0, Source(), useGpu: false).ToList();

        Assert.Equal("h264_nvenc", gpu[gpu.IndexOf("-c:v") + 1]);
        Assert.Contains("-hwaccel", gpu);
        // Without this NVENC ignores the forced key frames and cuts about 10 s segments while the playlist says 6.
        Assert.Equal("1", gpu[gpu.IndexOf("-forced-idr") + 1]);
        Assert.DoesNotContain("-forced-idr", cpu);
        Assert.Equal("libx264", cpu[cpu.IndexOf("-c:v") + 1]);
        Assert.DoesNotContain("-hwaccel", cpu);
    }

    [Fact]
    public void Arguments_ScaleOnlyPicturesWiderThan1920_AndUseTheChosenAudioTrack()
    {
        var wide = LivePlan.BuildArguments("in.mkv", "out", 0, Source(width: 3832, audio: 2), useGpu: false).ToList();
        var normal = LivePlan.BuildArguments("in.mkv", "out", 0, Source(width: 1920), useGpu: false).ToList();
        var unknown = LivePlan.BuildArguments("in.mkv", "out", 0, Source(width: null), useGpu: false).ToList();

        Assert.Equal("scale=1920:-2,format=yuv420p", wide[wide.IndexOf("-vf") + 1]);
        Assert.Equal("format=yuv420p", normal[normal.IndexOf("-vf") + 1]);
        Assert.Equal("format=yuv420p", unknown[unknown.IndexOf("-vf") + 1]);
        Assert.Contains("0:a:2", wide);
    }

    [Fact]
    public void Arguments_KeepPathsAsSingleItems_AndEscapePercentSigns()
    {
        var args = LivePlan.BuildArguments(@"C:\media\a b; calc & x.mkv", @"C:\data\100%\live", 0, Source(), useGpu: false);

        Assert.Equal(1, args.Count(a => a == @"C:\media\a b; calc & x.mkv"));
        Assert.Contains(args, a => a.Contains("100%%", StringComparison.Ordinal) && a.EndsWith("seg-%05d.ts", StringComparison.Ordinal));
    }

    [Fact]
    public void ProducedThrough_StopsAtTheFirstGap()
    {
        var have = new HashSet<int> { 5, 6, 7, 9 };

        Assert.Equal(7, LivePlan.ProducedThrough(5, 20, have.Contains));
        Assert.Equal(4, LivePlan.ProducedThrough(5, 20, _ => false));
        Assert.Equal(9, LivePlan.ProducedThrough(9, 10, have.Contains));
    }
}

public sealed class LiveRemuxPlanTests
{
    private static readonly LiveSource Source = new(Guid.NewGuid(), "media/ep.mkv", 0, 1920, 1, "bin", VideoEncoderMode.Auto, CopyVideo: true);

    [Fact]
    public void RemuxArguments_CopyVideo_ConvertTheChosenTrack_AndWriteAnEventPlaylist()
    {
        var args = LivePlan.BuildRemuxArguments("in.mkv", "out", Source).ToList();

        Assert.Equal("copy", args[args.IndexOf("-c:v") + 1]);
        Assert.Contains("0:a:1", args);
        Assert.Equal("event", args[args.IndexOf("-hls_playlist_type") + 1]);
        Assert.Equal("in.mkv", args[args.IndexOf("-i") + 1]);
        Assert.EndsWith(LivePlan.PlaylistFileName, args[^1]);
        Assert.DoesNotContain("-vf", args);
        Assert.DoesNotContain("-force_key_frames", args);
    }

    [Fact]
    public void SanitizedPlaylist_DropsHalfWrittenAndUnfinishedEntries()
    {
        const string text = "#EXTM3U\n#EXT-X-TARGETDURATION:8\n#EXTINF:6.0,\nseg-00000.ts\n#EXTINF:7.5,\nseg-00001.ts\n#EXTINF:6.0,\nseg-0";

        var playlist = LivePlan.SanitizeEventPlaylist(text, i => i <= 1);

        Assert.Contains("seg-00000.ts", playlist);
        Assert.Contains("seg-00001.ts", playlist);
        Assert.DoesNotContain("seg-0\n", playlist);
        Assert.DoesNotContain("ENDLIST", playlist);
        Assert.Contains("#EXT-X-TARGETDURATION:8", playlist);
    }

    [Fact]
    public void SanitizedPlaylist_KeepsTheEndMarkerOnlyWhenEverythingIsReady()
    {
        const string text = "#EXTM3U\n#EXTINF:6.0,\nseg-00000.ts\n#EXTINF:3.0,\nseg-00001.ts\n#EXT-X-ENDLIST\n";

        Assert.EndsWith("#EXT-X-ENDLIST\n", LivePlan.SanitizeEventPlaylist(text, _ => true));
        Assert.DoesNotContain("ENDLIST", LivePlan.SanitizeEventPlaylist(text, i => i == 0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("#EXTM3U\n#EXT-X-TARGETDURATION:6\n")]
    [InlineData("#EXTM3U\n#EXTINF:6.0,\nseg-00000.ts\n")]
    public void SanitizedPlaylist_IsNullUntilASegmentIsReady(string text)
    {
        Assert.Null(LivePlan.SanitizeEventPlaylist(text, _ => false));
    }

    [Fact]
    public void SanitizedPlaylist_RefusesEntriesThatAreNotSegmentNames()
    {
        const string text = "#EXTM3U\n#EXTINF:6.0,\n../evil.ts\n";

        Assert.Null(LivePlan.SanitizeEventPlaylist(text, _ => true));
    }
}

public sealed class StreamLayoutParserTests
{
    [Fact]
    public void ReadsTheFirstVideoWidth_AndAudioTracksInOrder()
    {
        const string json = """
            {"streams":[
              {"codec_type":"video","width":3832},
              {"codec_type":"audio","tags":{"language":"ita"},"disposition":{"default":0}},
              {"codec_type":"subtitle","tags":{"language":"eng"}},
              {"codec_type":"audio","tags":{"language":"eng"},"disposition":{"default":1}}
            ]}
            """;

        var layout = StreamLayoutParser.Parse(json);

        Assert.Equal(3832, layout.VideoWidth);
        Assert.Equal(2, layout.AudioTracks.Count);
        Assert.Equal(0, layout.AudioTracks[0].Ordinal);
        Assert.Equal("ita", layout.AudioTracks[0].Language);
        Assert.Equal(1, layout.AudioTracks[1].Ordinal);
        Assert.True(layout.AudioTracks[1].IsDefault);
    }

    [Fact]
    public void NoStreams_GivesAnEmptyLayout()
    {
        var layout = StreamLayoutParser.Parse("{}");

        Assert.Null(layout.VideoWidth);
        Assert.Empty(layout.AudioTracks);
    }

    [Theory]
    [InlineData("matroska,webm", "hevc", true)]
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", "hevc", true)]
    [InlineData("matroska,webm", "h264", true)]
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", "h264", false)]
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", "H264", false)]
    [InlineData(null, null, false)]
    [InlineData("matroska,webm", null, false)]
    public void VideoNeedsCheck_OnlyForContainersAndCodecsBrowsersMayLack(string? container, string? codec, bool expected)
    {
        Assert.Equal(expected, PlaybackHint.VideoNeedsCheck(container, codec));
    }
}

public sealed class LiveStreamServiceTests
{
    private sealed class FakeLookup(LiveSource? source, string? error = null) : ILiveSourceLookup
    {
        public Task<(LiveSource? Source, string? Error)> ResolveAsync(Guid fileId, bool copyVideo, int? audioOrdinal, CancellationToken cancellationToken) =>
            Task.FromResult((source is null ? null : source with { CopyVideo = copyVideo, AudioOrdinal = audioOrdinal ?? source.AudioOrdinal }, error));

        public IReadOnlyList<AudioTrack>? Tracks { get; set; }

        public Task<IReadOnlyList<AudioTrack>?> ListAudioTracksAsync(Guid fileId, CancellationToken cancellationToken) =>
            Task.FromResult(Tracks);
    }

    private sealed class FakeJob(int startSegment) : ILiveJob
    {
        public int StartSegment { get; } = startSegment;

        public bool HasExited { get; set; }

        public bool Failed { get; set; }

        public int Stops { get; private set; }

        public void Stop()
        {
            Stops++;
            HasExited = true;
        }
    }

    private sealed class FakeStarter : ILiveJobStarter
    {
        public List<(IReadOnlyList<string> Arguments, FakeJob Job)> Started { get; } = [];

        public bool CannotStart { get; set; }

        public ILiveJob? Start(string binDirectory, IReadOnlyList<string> arguments)
        {
            if (CannotStart)
            {
                return null;
            }

            var args = arguments.ToList();
            var job = new FakeJob(int.Parse(args[args.IndexOf("-start_number") + 1]));
            Started.Add((arguments, job));
            return job;
        }

        public bool UsedGpu(int startedIndex) => Started[startedIndex].Arguments.Contains("h264_nvenc");
    }

    private sealed class FakeStorage : ILiveStorage
    {
        public HashSet<(Guid, int)> Segments { get; } = [];

        public HashSet<Guid> Prepared { get; } = [];

        public bool Wiped { get; private set; }

        public string Prepare(Guid sessionId)
        {
            Prepared.Add(sessionId);
            return "live/" + sessionId.ToString("N");
        }

        public bool SegmentExists(Guid sessionId, int index) => Segments.Contains((sessionId, index));

        public string? Playlist { get; set; }

        public string? ReadPlaylist(Guid sessionId) => Playlist;

        public string SegmentPath(Guid sessionId, int index) => $"live/{sessionId:N}/{LivePlan.SegmentName(index)}";

        public void DeleteSegmentsBelow(Guid sessionId, int index) => Segments.RemoveWhere(s => s.Item1 == sessionId && s.Item2 < index);

        public void DeleteSession(Guid sessionId)
        {
            Prepared.Remove(sessionId);
            Segments.RemoveWhere(s => s.Item1 == sessionId);
        }

        public void WipeAll()
        {
            Wiped = true;
            Prepared.Clear();
            Segments.Clear();
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static LiveSource Source(VideoEncoderMode mode = VideoEncoderMode.Auto) =>
        new(Guid.NewGuid(), "media/movie.mkv", 600, 1920, 0, "bin", mode);

    private static (LiveStreamService Service, FakeStarter Starter, FakeStorage Storage, ManualTime Time) Make(LiveSource? source, string? error = null)
    {
        var starter = new FakeStarter();
        var storage = new FakeStorage();
        var time = new ManualTime();
        return (new LiveStreamService(new FakeLookup(source, error), starter, storage, time), starter, storage, time);
    }

    [Fact]
    public async Task Start_WithAStartPosition_BeginsAtTheSegmentThatContainsIt()
    {
        var (service, starter, _, _) = Make(Source());

        await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None, audioOrdinal: null, startSeconds: 62);

        var args = starter.Started[0].Arguments.ToList();
        Assert.Equal(10, starter.Started[0].Job.StartSegment);
        Assert.Equal("60", args[args.IndexOf("-ss") + 1]);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(1_000_000, 99)]
    public async Task Start_WithAnOddStartPosition_StaysInsideTheFile(double seconds, int expectedSegment)
    {
        var (service, starter, _, _) = Make(Source());

        await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None, audioOrdinal: null, startSeconds: seconds);

        Assert.Equal(expectedSegment, starter.Started[0].Job.StartSegment);
    }

    [Fact]
    public async Task Start_WhenTheVideoIsCopied_IgnoresTheStartPosition()
    {
        var (service, starter, _, _) = Make(Source());

        await service.StartAsync(Guid.NewGuid(), true, CancellationToken.None, audioOrdinal: null, startSeconds: 300);

        Assert.Equal(0, starter.Started[0].Job.StartSegment);
    }

    [Fact]
    public async Task Start_WithAChosenTrack_MapsThatTrack()
    {
        var (service, starter, _, _) = Make(Source());

        await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None, audioOrdinal: 2, startSeconds: 0);

        Assert.Contains("0:a:2", starter.Started[0].Arguments);
    }

    [Fact]
    public async Task AJobStartedMidFile_IsNotStoppedAsFarAhead_BeforeThePlayerAsks()
    {
        var (service, starter, storage, _) = Make(Source());
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None, audioOrdinal: null, startSeconds: 300)).SessionId!.Value;
        for (var i = 50; i <= 70; i++)
        {
            storage.Segments.Add((id, i));
        }

        service.Maintain();

        Assert.Equal(0, starter.Started[0].Job.Stops);
    }

    [Fact]
    public async Task Start_CreatesASession_AndStartsFfmpegAtTheBeginning()
    {
        var (service, starter, storage, _) = Make(Source());

        var result = await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None);

        Assert.NotNull(result.SessionId);
        Assert.Single(starter.Started);
        Assert.Equal(0, starter.Started[0].Job.StartSegment);
        Assert.Contains(result.SessionId!.Value, storage.Prepared);
        Assert.StartsWith("#EXTM3U", service.GetPlaylist(result.SessionId.Value));
    }

    [Fact]
    public async Task Start_WhenTheFileCannotBeStreamed_ReturnsThePlainReason()
    {
        var (service, starter, _, _) = Make(null, "FFmpeg is not set up.");

        var result = await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None);

        Assert.Null(result.SessionId);
        Assert.Equal("FFmpeg is not set up.", result.Error);
        Assert.Empty(starter.Started);
    }

    [Fact]
    public async Task Start_WhenFfmpegCannotRun_FailsAndLeavesNothingBehind()
    {
        var (service, starter, storage, _) = Make(Source());
        starter.CannotStart = true;

        var result = await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None);

        Assert.Null(result.SessionId);
        Assert.Empty(storage.Prepared);
        Assert.Equal(0, service.SessionCount);
    }

    [Fact]
    public async Task OnlyTwoSessionsAtOnce_TheOldestIsStoppedAndRemoved()
    {
        var (service, starter, storage, time) = Make(Source());

        var first = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;
        time.Now = time.Now.AddMinutes(1);
        var second = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;
        time.Now = time.Now.AddMinutes(1);
        var third = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;

        Assert.Equal(2, service.SessionCount);
        Assert.Null(service.GetPlaylist(first));
        Assert.NotNull(service.GetPlaylist(second));
        Assert.NotNull(service.GetPlaylist(third));
        Assert.DoesNotContain(first, storage.Prepared);
        Assert.Equal(1, starter.Started[0].Job.Stops);
    }

    [Fact]
    public async Task UnknownSessionsAndOutOfRangeSegments_AreRefused()
    {
        var (service, _, _, _) = Make(Source());
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;

        Assert.Null(service.GetPlaylist(Guid.NewGuid()));
        Assert.Null(await service.GetSegmentPathAsync(Guid.NewGuid(), 0, CancellationToken.None));
        Assert.Null(await service.GetSegmentPathAsync(id, -1, CancellationToken.None));
        Assert.Null(await service.GetSegmentPathAsync(id, 100, CancellationToken.None));
    }

    [Fact]
    public async Task AnExistingSegment_IsServedWithoutRestartingFfmpeg()
    {
        var (service, starter, storage, _) = Make(Source());
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;
        storage.Segments.Add((id, 3));

        var path = await service.GetSegmentPathAsync(id, 3, CancellationToken.None);

        Assert.EndsWith("seg-00003.ts", path);
        Assert.Single(starter.Started);
    }

    [Fact]
    public async Task ASegmentJustAheadOfTheRunningJob_IsWaitedFor_NotRestarted()
    {
        var (service, starter, storage, _) = Make(Source());
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;
        storage.Segments.Add((id, 0));

        var request = service.GetSegmentPathAsync(id, 2, CancellationToken.None);
        await Task.Delay(50);
        storage.Segments.Add((id, 2));
        var path = await request;

        Assert.EndsWith("seg-00002.ts", path);
        Assert.Single(starter.Started);
    }

    [Fact]
    public async Task ASeekFarAhead_RestartsFfmpegThere()
    {
        var (service, starter, storage, _) = Make(Source());
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;

        var request = service.GetSegmentPathAsync(id, 50, CancellationToken.None);
        await Task.Delay(50);
        storage.Segments.Add((id, 50));
        var path = await request;

        Assert.EndsWith("seg-00050.ts", path);
        Assert.Equal(2, starter.Started.Count);
        Assert.Equal(50, starter.Started[1].Job.StartSegment);
        Assert.Equal(1, starter.Started[0].Job.Stops);
    }

    [Fact]
    public async Task ASeekBackwards_RestartsFfmpegAtTheEarlierSegment()
    {
        var (service, starter, storage, _) = Make(Source());
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;
        var jump = service.GetSegmentPathAsync(id, 40, CancellationToken.None);
        await Task.Delay(30);
        storage.Segments.Add((id, 40));
        await jump;

        var back = service.GetSegmentPathAsync(id, 20, CancellationToken.None);
        await Task.Delay(30);
        storage.Segments.Add((id, 20));
        await back;

        Assert.Equal(20, starter.Started[^1].Job.StartSegment);
    }

    [Fact]
    public async Task WhenTheGraphicsCardFails_AutoMode_FallsBackToTheCpuAndRemembersIt()
    {
        var (service, starter, storage, _) = Make(Source(VideoEncoderMode.Auto));
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;
        Assert.True(starter.UsedGpu(0));
        starter.Started[0].Job.HasExited = true;
        starter.Started[0].Job.Failed = true;

        var request = service.GetSegmentPathAsync(id, 0, CancellationToken.None);
        await Task.Delay(50);
        storage.Segments.Add((id, 0));
        await request;

        Assert.Equal(2, starter.Started.Count);
        Assert.False(starter.UsedGpu(1));

        // A new session now goes straight to the CPU.
        await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None);
        Assert.False(starter.UsedGpu(2));
    }

    [Fact]
    public async Task WhenFfmpegFailsAndNothingElseCanBeTried_TheSegmentIsRefused_WithoutARestartLoop()
    {
        var (service, starter, _, _) = Make(Source(VideoEncoderMode.Cpu));
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;
        starter.Started[0].Job.HasExited = true;
        starter.Started[0].Job.Failed = true;

        var path = await service.GetSegmentPathAsync(id, 0, CancellationToken.None);

        Assert.Null(path);
        Assert.Single(starter.Started);
    }

    [Fact]
    public async Task Stop_EndsTheJob_AndDeletesTheFolder()
    {
        var (service, starter, storage, _) = Make(Source());
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;

        service.Stop(id);

        Assert.Equal(1, starter.Started[0].Job.Stops);
        Assert.DoesNotContain(id, storage.Prepared);
        Assert.Null(service.GetPlaylist(id));
    }

    [Fact]
    public async Task Maintain_EndsIdleSessions()
    {
        var (service, starter, storage, time) = Make(Source());
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;

        time.Now = time.Now.AddMinutes(29);
        service.Maintain();
        Assert.NotNull(service.GetPlaylist(id));

        time.Now = time.Now.AddMinutes(31);
        service.Maintain();

        Assert.Equal(0, service.SessionCount);
        Assert.Equal(1, starter.Started[0].Job.Stops);
        Assert.DoesNotContain(id, storage.Prepared);
    }

    [Fact]
    public async Task Maintain_StopsAJobThatRunsFarAhead_AndTrimsOldSegments()
    {
        var (service, starter, storage, _) = Make(Source());
        var id = (await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None)).SessionId!.Value;
        for (var i = 0; i <= 90; i++)
        {
            storage.Segments.Add((id, i));
        }

        // The player is at segment 50; the job has produced through segment 90 (more than 40 ahead is not yet reached).
        await service.GetSegmentPathAsync(id, 50, CancellationToken.None);
        service.Maintain();
        Assert.Equal(0, starter.Started[0].Job.Stops);
        Assert.False(storage.Segments.Contains((id, 10)), "segments far behind the player are removed");
        Assert.True(storage.Segments.Contains((id, 20)));

        // The player is still at 40 while the job reaches 90 (50 ahead): stop it.
        for (var i = 0; i <= 90; i++)
        {
            storage.Segments.Add((id, i));
        }

        await service.GetSegmentPathAsync(id, 40, CancellationToken.None);
        service.Maintain();

        Assert.Equal(1, starter.Started[0].Job.Stops);
    }

    [Fact]
    public async Task Shutdown_StopsEverything_AndWipesTheFolder()
    {
        var (service, starter, storage, _) = Make(Source());
        await service.StartAsync(Guid.NewGuid(), false, CancellationToken.None);

        service.Shutdown();

        Assert.Equal(1, starter.Started[0].Job.Stops);
        Assert.True(storage.Wiped);
        Assert.Equal(0, service.SessionCount);
    }

    private static async Task<Guid> StartCopyAsync(LiveStreamService service) =>
        (await service.StartAsync(Guid.NewGuid(), true, CancellationToken.None)).SessionId!.Value;

    [Fact]
    public async Task CopyMode_StartsFfmpegWithCopiedVideo_AndNoGpu()
    {
        var (service, starter, _, _) = Make(Source());
        await StartCopyAsync(service);

        var args = starter.Started[0].Arguments.ToList();
        Assert.Equal("copy", args[args.IndexOf("-c:v") + 1]);
        Assert.Equal("aac", args[args.IndexOf("-c:a") + 1]);
        Assert.Contains("event", args);
        Assert.DoesNotContain("-hwaccel", args);
        Assert.DoesNotContain("-ss", args);
    }

    [Fact]
    public async Task CopyMode_PlaylistWaitsForTheFirstSegment_ThenListsOnlyFinishedOnes()
    {
        var (service, _, storage, _) = Make(Source());
        var id = await StartCopyAsync(service);
        storage.Playlist = "#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:7\n#EXT-X-PLAYLIST-TYPE:EVENT\n#EXTINF:6.0,\nseg-00000.ts\n#EXTINF:6.0,\nseg-00001.ts\n";

        var request = service.GetPlaylistAsync(id, CancellationToken.None);
        await Task.Delay(50);
        Assert.False(request.IsCompleted);
        storage.Segments.Add((id, 0));
        var playlist = await request;

        Assert.Contains("seg-00000.ts", playlist);
        Assert.DoesNotContain("seg-00001.ts", playlist);
        Assert.Contains("#EXT-X-TARGETDURATION:7", playlist);
        Assert.DoesNotContain("#EXT-X-ENDLIST", playlist);
    }

    [Fact]
    public async Task CopyMode_WhenFfmpegEndsWithoutAnySegment_ThePlaylistIsRefused()
    {
        var (service, starter, _, _) = Make(Source());
        var id = await StartCopyAsync(service);
        starter.Started[0].Job.HasExited = true;
        starter.Started[0].Job.Failed = true;

        Assert.Null(await service.GetPlaylistAsync(id, CancellationToken.None));
    }

    [Fact]
    public async Task CopyMode_SegmentsAreNeverRestarted_AndOldOnesAreKept()
    {
        var (service, starter, storage, _) = Make(Source());
        var id = await StartCopyAsync(service);
        for (var i = 0; i <= 90; i++)
        {
            storage.Segments.Add((id, i));
        }

        await service.GetSegmentPathAsync(id, 80, CancellationToken.None);
        service.Maintain();
        starter.Started[0].Job.HasExited = true;

        Assert.True(storage.Segments.Contains((id, 0)));
        Assert.Equal(0, starter.Started[0].Job.Stops);
        Assert.Null(await service.GetSegmentPathAsync(id, 500, CancellationToken.None));
        Assert.Single(starter.Started);
    }

    [Theory]
    [InlineData("eac3", 1, true)]
    [InlineData("ac3", 2, true)]
    [InlineData("dts", 1, true)]
    [InlineData("aac", 1, false)]
    [InlineData("opus", 1, false)]
    [InlineData(null, 1, false)]
    [InlineData("eac3", 0, false)]
    public void AudioNeedsCheck_OnlyForCodecsBrowsersMayNotDecode(string? codec, int streams, bool expected)
    {
        Assert.Equal(expected, PlaybackHint.AudioNeedsCheck(codec, streams));
    }
}
