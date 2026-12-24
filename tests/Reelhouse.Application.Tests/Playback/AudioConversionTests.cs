using Reelhouse.Application.Playback;
using Reelhouse.Application.Playback.Conversion;
using Xunit;

namespace Reelhouse.Application.Tests.Playback;

public sealed class ConversionRulesTests
{
    private static readonly DateTime Stamp = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Key_ChangesWhenTheFileChanges_AndIsValid()
    {
        var id = Guid.NewGuid();
        var key = ConversionRules.KeyFor(id, 100, Stamp);

        Assert.True(ConversionRules.IsValidKey(key));
        Assert.NotEqual(key, ConversionRules.KeyFor(id, 101, Stamp));
        Assert.NotEqual(key, ConversionRules.KeyFor(id, 100, Stamp.AddSeconds(1)));
        Assert.Equal(id.ToString("N"), ConversionRules.FileIdPart(key));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("../secret")]
    [InlineData("0123456789abcdef0123456789abcdef-1")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF-1-2")]
    [InlineData("0123456789abcdef0123456789abcdef-1-2.mp4")]
    [InlineData("0123456789abcdef0123456789abcdef-1-2\\x")]
    public void Keys_ThatCouldEscapeTheFolder_AreRejected(string key)
    {
        Assert.False(ConversionRules.IsValidKey(key));
        Assert.Null(ConversionRules.FileIdPart(key));
    }

    [Fact]
    public void Arguments_CopyVideo_ConvertFirstAudio_AndKeepPathsAsSingleItems()
    {
        var args = ConversionRules.BuildArguments(@"C:\media\a b; calc & x.mkv", @"C:\cache\out.partial", "h264");

        Assert.Contains(@"C:\media\a b; calc & x.mkv", args);
        Assert.Equal(1, args.Count(a => a == @"C:\media\a b; calc & x.mkv"));
        Assert.Equal(@"C:\cache\out.partial", args[^1]);
        Assert.Equal("-i", args[args.ToList().IndexOf(@"C:\media\a b; calc & x.mkv") - 1]);
        Assert.Equal("copy", args[args.ToList().IndexOf("-c:v") + 1]);
        Assert.Equal("aac", args[args.ToList().IndexOf("-c:a") + 1]);
        Assert.Contains("0:a:0", args);
        Assert.Contains("-sn", args);
        Assert.DoesNotContain("-tag:v", args);
    }

    [Fact]
    public void OldKeysWithoutAVersion_StayValid_ButNeverMatchTheCurrentKey()
    {
        var id = Guid.NewGuid();
        var old = $"{id:N}-100-{Stamp.Ticks}";

        Assert.True(ConversionRules.IsValidKey(old));
        Assert.NotEqual(old, ConversionRules.KeyFor(id, 100, Stamp));
        Assert.Equal(id.ToString("N"), ConversionRules.FileIdPart(old));
    }

    [Fact]
    public void Arguments_MapTheRequestedAudioTrack()
    {
        var args = ConversionRules.BuildArguments("in.mkv", "out.partial", "h264", audioOrdinal: 2);

        Assert.Contains("0:a:2", args);
        Assert.DoesNotContain("0:a:0", args);
    }

    [Fact]
    public void Estimate_AddsTheAudioTrackToTheSourceSize()
    {
        Assert.Equal(1000, ConversionRules.EstimateBytes(1000, null));
        Assert.True(ConversionRules.EstimateBytes(1000, 3600) > 1000 + 3600 * 48_000);
    }

    [Fact]
    public void Hevc_IsTaggedHvc1_SoBrowsersAcceptIt()
    {
        var args = ConversionRules.BuildArguments("in.mkv", "out.partial", "HEVC");

        Assert.Equal("hvc1", args[args.ToList().IndexOf("-tag:v") + 1]);
    }

    [Theory]
    [InlineData("out_time_us=30000000", 100.0, 30)]
    [InlineData("out_time_us=100000000", 100.0, 99)]
    [InlineData("out_time_us=250000000", 100.0, 99)]
    [InlineData("out_time_us=-5", 100.0, null)]
    [InlineData("out_time_us=N/A", 100.0, null)]
    [InlineData("frame=100", 100.0, null)]
    [InlineData("out_time_us=1000000", null, null)]
    [InlineData("out_time_us=1000000", 0.0, null)]
    public void Progress_IsReadFromFfmpegOutput(string line, double? duration, int? expected)
    {
        Assert.Equal(expected, ConversionRules.ParseProgress(line, duration));
    }

    [Fact]
    public void Eviction_RemovesLeastRecentlyUsed_AndNeverTheKeptCopy()
    {
        var entries = new[]
        {
            new CacheEntry("old", 40, Stamp.AddDays(-3)),
            new CacheEntry("mid", 40, Stamp.AddDays(-2)),
            new CacheEntry("new", 40, Stamp.AddDays(-1)),
        };

        Assert.Empty(ConversionRules.SelectEvictions(entries, 0, 200, null));
        Assert.Equal(["old"], ConversionRules.SelectEvictions(entries, 50, 150, null));
        Assert.Equal(["old", "mid"], ConversionRules.SelectEvictions(entries, 90, 150, null));
        Assert.Equal(["mid"], ConversionRules.SelectEvictions(entries, 50, 150, "old"));
    }
}

public sealed class AudioConversionServiceTests
{
    private static readonly DateTime Stamp = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private sealed class FakeLookup(ConversionSource? source) : IConversionSourceLookup
    {
        public ConversionSource? Source { get; set; } = source;

        public Task<ConversionSource?> ResolveAsync(Guid fileId, CancellationToken cancellationToken) =>
            Task.FromResult(Source is not null && Source.FileId == fileId ? Source : null);
    }

    private sealed class FakeCache : IConversionCache
    {
        public Dictionary<string, (long Size, DateTime Used)> Files { get; } = [];

        public List<string> Temps { get; } = [];

        public long Free { get; set; } = long.MaxValue;

        public bool Exists(string key) => Files.ContainsKey(key);

        public string? Open(string key) => Files.ContainsKey(key) ? "cache/" + key : null;

        public string NewTempPath(string key)
        {
            var temp = "cache/" + key + ".partial";
            Temps.Add(temp);
            return temp;
        }

        public void Commit(string tempPath, string key)
        {
            Temps.Remove(tempPath);
            Files[key] = (1000, Stamp);
        }

        public void DiscardTemp(string tempPath) => Temps.Remove(tempPath);

        public IReadOnlyList<CacheEntry> List() => Files.Select(f => new CacheEntry(f.Key, f.Value.Size, f.Value.Used)).ToList();

        public void Delete(string key) => Files.Remove(key);

        public void Clear() => Files.Clear();

        public long FreeBytes() => Free;

        public void CleanPartials() => Temps.Clear();
    }

    private sealed class FakeTracks(params AudioTrack[] tracks) : IAudioTrackLister
    {
        public Task<IReadOnlyList<AudioTrack>?> ListAsync(string binDirectory, string fullPath, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AudioTrack>?>(tracks);
    }

    private sealed class FakeRunner : IFfmpegRunner
    {
        public int Runs { get; private set; }

        public FfmpegRunResult Result { get; set; } = FfmpegRunResult.Ok();

        public TaskCompletionSource? Gate { get; set; }

        public IReadOnlyList<string>? LastArguments { get; private set; }

        public async Task<FfmpegRunResult> RunAsync(string binDirectory, IReadOnlyList<string> arguments, double? durationSeconds, TimeSpan timeout, Action<int> progress, CancellationToken cancellationToken)
        {
            Runs++;
            LastArguments = arguments;
            progress(42);
            if (Gate is not null)
            {
                await Gate.Task.WaitAsync(cancellationToken);
            }

            return Result;
        }
    }

    private static ConversionSource Source(Guid? id = null, string? bin = "bin", long size = 1000, long max = 100_000) =>
        new(id ?? Guid.NewGuid(), "media/movie.mkv", size, Stamp, null, "h264", bin, max);

    private static string Key(ConversionSource s) => ConversionRules.KeyFor(s.FileId, s.SizeBytes, s.LastWriteUtc);

    [Fact]
    public async Task Convert_MakesACopy_ThenReportsReady()
    {
        var source = Source();
        var cache = new FakeCache();
        var runner = new FakeRunner();
        var service = new AudioConversionService(new FakeLookup(source), cache, runner, new FakeTracks());

        await service.ConvertAsync(source.FileId, CancellationToken.None);

        Assert.True(cache.Exists(Key(source)));
        Assert.Empty(cache.Temps);
        Assert.Equal(ConversionStatus.Ready, (await service.GetStateAsync(source.FileId, CancellationToken.None)).Status);
        Assert.NotNull(await service.OpenReadyAsync(source.FileId, CancellationToken.None));
        Assert.Contains("media/movie.mkv", runner.LastArguments!);
    }

    [Fact]
    public async Task Convert_MapsTheEnglishTrack_NotTheFirst()
    {
        var source = Source();
        var runner = new FakeRunner();
        var service = new AudioConversionService(
            new FakeLookup(source), new FakeCache(), runner,
            new FakeTracks(new AudioTrack(0, "ita", false), new AudioTrack(1, "eng", false)));

        await service.ConvertAsync(source.FileId, CancellationToken.None);

        var args = runner.LastArguments!.ToList();
        Assert.Equal("0:a:1", args[args.LastIndexOf("-map") + 1]);
    }

    [Fact]
    public async Task Convert_WhenTheTrackListIsUnavailable_UsesTheFirstTrack()
    {
        var source = Source();
        var runner = new FakeRunner();
        var service = new AudioConversionService(new FakeLookup(source), new FakeCache(), runner, new NoTracks());

        await service.ConvertAsync(source.FileId, CancellationToken.None);

        Assert.Contains("0:a:0", runner.LastArguments!);
    }

    private sealed class NoTracks : IAudioTrackLister
    {
        public Task<IReadOnlyList<AudioTrack>?> ListAsync(string binDirectory, string fullPath, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AudioTrack>?>(null);
    }

    [Fact]
    public async Task Convert_WhenACopyExists_DoesNotRunFfmpegAgain()
    {
        var source = Source();
        var cache = new FakeCache();
        cache.Files[Key(source)] = (1000, Stamp);
        var runner = new FakeRunner();
        var service = new AudioConversionService(new FakeLookup(source), cache, runner, new FakeTracks());

        var state = await service.RequestAsync(source.FileId, CancellationToken.None);
        await service.ConvertAsync(source.FileId, CancellationToken.None);

        Assert.Equal(ConversionStatus.Ready, state.Status);
        Assert.Equal(0, runner.Runs);
    }

    [Fact]
    public async Task Request_IsSingleFlight_PerFile()
    {
        var source = Source();
        var service = new AudioConversionService(new FakeLookup(source), new FakeCache(), new FakeRunner(), new FakeTracks());

        var first = await service.RequestAsync(source.FileId, CancellationToken.None);
        var second = await service.RequestAsync(source.FileId, CancellationToken.None);

        Assert.Equal(ConversionStatus.Queued, first.Status);
        Assert.Equal(ConversionStatus.Queued, second.Status);

        using var stop = new CancellationTokenSource();
        var runner = new FakeRunner();
        var cache = new FakeCache();
        var queued = new AudioConversionService(new FakeLookup(source), cache, runner, new FakeTracks());
        await queued.RequestAsync(source.FileId, CancellationToken.None);
        await queued.RequestAsync(source.FileId, CancellationToken.None);
        var loop = queued.RunQueueAsync(_ => { }, stop.Token);
        await WaitForAsync(() => cache.Exists(Key(source)));
        await stop.CancelAsync();
        await loop;

        Assert.Equal(1, runner.Runs);
    }

    [Fact]
    public async Task Progress_IsReportedWhileConverting()
    {
        var source = Source();
        var runner = new FakeRunner { Gate = new TaskCompletionSource() };
        var service = new AudioConversionService(new FakeLookup(source), new FakeCache(), runner, new FakeTracks());

        var run = service.ConvertAsync(source.FileId, CancellationToken.None);
        await WaitForAsync(() => runner.Runs == 1);
        var state = await service.GetStateAsync(source.FileId, CancellationToken.None);
        runner.Gate.SetResult();
        await run;

        Assert.Equal(ConversionStatus.Converting, state.Status);
        Assert.Equal(42, state.Percent);
    }

    [Fact]
    public async Task FfmpegFailure_RemovesTheTempFile_AndGivesAGenericMessage()
    {
        var source = Source();
        var cache = new FakeCache();
        var runner = new FakeRunner { Result = FfmpegRunResult.Fail(@"C:\secret\path: Invalid data") };
        var service = new AudioConversionService(new FakeLookup(source), cache, runner, new FakeTracks());

        await service.ConvertAsync(source.FileId, CancellationToken.None);
        var state = await service.GetStateAsync(source.FileId, CancellationToken.None);

        Assert.Equal(ConversionStatus.Failed, state.Status);
        Assert.Equal(AudioConversionService.FailedMessage, state.Message);
        Assert.DoesNotContain("secret", state.Message);
        Assert.Empty(cache.Temps);
        Assert.Empty(cache.Files);
    }

    [Fact]
    public async Task Cancellation_RemovesTheTempFile()
    {
        var source = Source();
        var cache = new FakeCache();
        var runner = new FakeRunner { Gate = new TaskCompletionSource() };
        var service = new AudioConversionService(new FakeLookup(source), cache, runner, new FakeTracks());
        using var cts = new CancellationTokenSource();

        var run = service.ConvertAsync(source.FileId, cts.Token);
        await WaitForAsync(() => runner.Runs == 1);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Empty(cache.Temps);
        Assert.Empty(cache.Files);
    }

    [Fact]
    public async Task NoFfmpegFolder_FailsWithoutRunning()
    {
        var source = Source(bin: null);
        var runner = new FakeRunner();
        var service = new AudioConversionService(new FakeLookup(source), new FakeCache(), runner, new FakeTracks());

        await service.ConvertAsync(source.FileId, CancellationToken.None);

        Assert.Equal(AudioConversionService.NoFfmpegMessage, (await service.GetStateAsync(source.FileId, CancellationToken.None)).Message);
        Assert.Equal(0, runner.Runs);
    }

    [Fact]
    public async Task NotEnoughDiskSpace_FailsWithoutRunning()
    {
        var source = Source();
        var runner = new FakeRunner();
        var service = new AudioConversionService(new FakeLookup(source), new FakeCache { Free = 10 }, runner, new FakeTracks());

        await service.ConvertAsync(source.FileId, CancellationToken.None);

        Assert.Equal(AudioConversionService.NoSpaceMessage, (await service.GetStateAsync(source.FileId, CancellationToken.None)).Message);
        Assert.Equal(0, runner.Runs);
    }

    [Fact]
    public async Task AFileLargerThanTheCacheLimit_Fails()
    {
        var source = Source(size: 5000, max: 1000);
        var runner = new FakeRunner();
        var service = new AudioConversionService(new FakeLookup(source), new FakeCache(), runner, new FakeTracks());

        await service.ConvertAsync(source.FileId, CancellationToken.None);

        Assert.Equal(AudioConversionService.TooBigMessage, (await service.GetStateAsync(source.FileId, CancellationToken.None)).Message);
        Assert.Equal(0, runner.Runs);
    }

    [Fact]
    public async Task OldCopies_AreEvicted_ToStayUnderTheLimit_AndStaleCopiesOfTheSameFileAreRemoved()
    {
        var source = Source(size: 1000, max: 2500);
        var cache = new FakeCache();
        var otherOld = ConversionRules.KeyFor(Guid.NewGuid(), 1, Stamp);
        var otherNew = ConversionRules.KeyFor(Guid.NewGuid(), 2, Stamp);
        var sameFileStale = ConversionRules.KeyFor(source.FileId, 999, Stamp);
        cache.Files[otherOld] = (1000, Stamp.AddDays(-5));
        cache.Files[otherNew] = (1000, Stamp.AddDays(-1));
        cache.Files[sameFileStale] = (500, Stamp.AddDays(-9));
        var service = new AudioConversionService(new FakeLookup(source), cache, new FakeRunner(), new FakeTracks());

        await service.ConvertAsync(source.FileId, CancellationToken.None);

        Assert.True(cache.Exists(Key(source)));
        Assert.False(cache.Exists(sameFileStale));
        Assert.False(cache.Exists(otherOld));
        Assert.True(cache.Exists(otherNew));
    }

    [Fact]
    public async Task UnknownFile_IsNotFound()
    {
        var service = new AudioConversionService(new FakeLookup(null), new FakeCache(), new FakeRunner(), new FakeTracks());

        Assert.Equal(ConversionStatus.NotFound, (await service.RequestAsync(Guid.NewGuid(), CancellationToken.None)).Status);
        Assert.Null(await service.OpenReadyAsync(Guid.NewGuid(), CancellationToken.None));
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

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}
