using Reelhouse.Application.Scanning;
using Reelhouse.Domain.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests.Scanning;

public sealed class ScanRunnerTests
{
    private static readonly Guid LibraryId = Guid.NewGuid();
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "rh-scan");

    private static string FileAt(string name) => Path.Combine(Root, name);

    private static readonly ProbeResult Facts = new("matroska", 60, "h264", 1, 0, "aac");

    [Fact]
    public async Task FirstScanAddsAndProbesEveryFile()
    {
        var fixture = new Fixture();
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("a.mkv"), 10, DateTime.UtcNow));
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("b.mkv"), 20, DateTime.UtcNow));

        var job = await fixture.RunAsync();

        Assert.Equal(ScanStatus.Completed, job.Status);
        Assert.Equal(2, job.FilesAdded);
        Assert.Equal(2, job.FilesProbed);
        Assert.Equal(2, fixture.Prober.Calls);
        Assert.All(fixture.Store.Files.Values, file => Assert.Equal(ProbeStatus.Probed, file.ProbeStatus));
    }

    [Fact]
    public async Task UnchangedRescanDoesNotProbeAgain()
    {
        var fixture = new Fixture();
        var written = DateTime.UtcNow;
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("a.mkv"), 10, written));
        await fixture.RunAsync();

        var second = await fixture.RunAsync();

        Assert.Equal(ScanStatus.Completed, second.Status);
        Assert.Equal(0, second.FilesAdded);
        Assert.Equal(1, fixture.Prober.Calls);
    }

    [Fact]
    public async Task FileProbedBeforeAudioCodecsWereRecorded_IsProbedOnceMore_ThenLeftAlone()
    {
        var fixture = new Fixture();
        var written = DateTime.UtcNow;
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("a.mkv"), 10, written));
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("b.mkv"), 20, written));
        await fixture.RunAsync();

        // Simulate rows saved by an older version: audio stream present, codec never recorded.
        var old = fixture.Store.Files.Values.Single(f => f.Path == FileAt("a.mkv"));
        old.ApplyProbe(new ProbeResult("matroska", 60, "h264", 1, 0, null), DateTime.UtcNow);
        var before = fixture.Prober.Calls;

        var second = await fixture.RunAsync();
        var third = await fixture.RunAsync();

        Assert.Equal(before + 1, fixture.Prober.Calls);
        Assert.Equal(1, second.FilesProbed);
        Assert.Equal(0, third.FilesProbed);
        Assert.Equal("aac", old.AudioCodec);
    }

    [Fact]
    public async Task MissingFileIsMarkedNotDeleted()
    {
        var fixture = new Fixture();
        var written = DateTime.UtcNow;
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("a.mkv"), 10, written));
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("b.mkv"), 20, written));
        await fixture.RunAsync();

        fixture.FileSystem.Files.RemoveAt(1);
        var second = await fixture.RunAsync();

        Assert.Equal(1, second.FilesMissing);
        Assert.Equal(2, fixture.Store.Files.Count);
        Assert.Single(fixture.Store.Files.Values, file => file.Status == FileStatus.Missing);
    }

    [Fact]
    public async Task ChangedFileIsProbedAgain()
    {
        var fixture = new Fixture();
        var written = DateTime.UtcNow;
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("a.mkv"), 10, written));
        await fixture.RunAsync();

        fixture.FileSystem.Files[0] = new DiscoveredFile(FileAt("a.mkv"), 99, written.AddMinutes(1));
        var second = await fixture.RunAsync();

        Assert.Equal(1, second.FilesChanged);
        Assert.Equal(2, fixture.Prober.Calls);
    }

    [Fact]
    public async Task ProbeFailureIsRecordedAndNotRetriedUntilChanged()
    {
        var fixture = new Fixture { Responder = _ => ProbeOutcome.Failed("broken") };
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("a.mkv"), 10, DateTime.UtcNow));

        var first = await fixture.RunAsync();
        var second = await fixture.RunAsync();

        Assert.Equal(1, first.ProbeFailures);
        Assert.Equal(ScanStatus.Completed, second.Status);
        Assert.Equal(1, fixture.Prober.Calls);
    }

    [Fact]
    public async Task MissingFfprobeFailsTheScan()
    {
        var fixture = new Fixture { Responder = _ => ProbeOutcome.Unavailable("missing") };
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("a.mkv"), 10, DateTime.UtcNow));

        var job = await fixture.RunAsync();

        Assert.Equal(ScanStatus.Failed, job.Status);
        Assert.NotNull(job.ErrorSummary);
    }

    [Fact]
    public async Task NoFfmpegFolderIndexesFilesWithoutProbing()
    {
        var fixture = new Fixture { BinDirectory = null };
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("a.mkv"), 10, DateTime.UtcNow));

        var job = await fixture.RunAsync();

        Assert.Equal(ScanStatus.Completed, job.Status);
        Assert.Equal(0, fixture.Prober.Calls);
        Assert.Equal(ProbeStatus.NotProbed, fixture.Store.Files.Values.Single().ProbeStatus);
    }

    [Fact]
    public async Task CancellationStopsTheScanAndSkipsMissingMarks()
    {
        using var cancel = new CancellationTokenSource();
        var fixture = new Fixture
        {
            Responder = _ =>
            {
                cancel.Cancel();
                return ProbeOutcome.Probed(Facts);
            },
        };
        var written = DateTime.UtcNow;
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("a.mkv"), 10, written));
        fixture.FileSystem.Files.Add(new DiscoveredFile(FileAt("b.mkv"), 20, written));

        var job = await fixture.RunAsync(cancel.Token);

        Assert.Equal(ScanStatus.Cancelled, job.Status);
        Assert.Equal(0, job.FilesMissing);
        Assert.Single(fixture.Store.Files);
    }

    private sealed class Fixture
    {
        public FakeFileSystem FileSystem { get; } = new();

        public FakeProber Prober { get; } = new();

        public FakeStore Store { get; } = new();

        public Func<string, ProbeOutcome> Responder { get; set; } = _ => ProbeOutcome.Probed(Facts);

        public string? BinDirectory { get; set; } = "C:\\ffmpeg\\bin";

        public async Task<ScanJob> RunAsync(CancellationToken cancellationToken = default)
        {
            var job = ScanJob.Create(Guid.NewGuid(), LibraryId, DateTime.UtcNow);
            Store.Job = job;
            Prober.Responder = Responder;

            var runner = new ScanRunner(
                Store,
                FileSystem,
                Prober,
                new FakeFfmpeg(BinDirectory),
                TimeProvider.System);

            await runner.RunAsync(job.Id, new ScanTarget(LibraryId, Root), cancellationToken);
            return Store.Job!;
        }
    }

    private sealed class FakeFileSystem : IScanFileSystem
    {
        public List<DiscoveredFile> Files { get; } = new();

        public async IAsyncEnumerable<DiscoveredFile> EnumerateVideoFilesAsync(
            string rootPath,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var file in Files.ToList())
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
                yield return file;
            }
        }
    }

    private sealed class FakeProber : IMediaProber
    {
        public Func<string, ProbeOutcome> Responder { get; set; } = _ => ProbeOutcome.Probed(Facts);

        public int Calls { get; private set; }

        public Task<ProbeOutcome> ProbeAsync(string binDirectory, string fullPath, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Responder(fullPath));
        }
    }

    private sealed class FakeFfmpeg(string? binDirectory) : IFfmpegSettings
    {
        public Task<string?> GetBinDirectoryAsync(CancellationToken cancellationToken) => Task.FromResult(binDirectory);
    }

    private sealed class FakeStore : IScanStore
    {
        public ScanJob? Job { get; set; }

        public Dictionary<Guid, MediaFile> Files { get; } = new();

        public Task<ScanJob?> FindJobAsync(Guid jobId, CancellationToken cancellationToken) =>
            Task.FromResult(Job is not null && Job.Id == jobId ? Job : null);

        public Task<IReadOnlyList<ScanJob>> FindUnfinishedJobsAsync(CancellationToken cancellationToken)
        {
            IReadOnlyList<ScanJob> jobs = Job is not null && !Job.IsFinished ? new[] { Job } : Array.Empty<ScanJob>();
            return Task.FromResult(jobs);
        }

        public Task SaveJobAsync(ScanJob job, CancellationToken cancellationToken)
        {
            Job = job;
            return Task.CompletedTask;
        }

        public Task<Dictionary<string, FileSnapshot>> LoadFileIndexAsync(Guid libraryId, CancellationToken cancellationToken)
        {
            var index = new Dictionary<string, FileSnapshot>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Files.Values.Where(file => file.LibraryId == libraryId))
            {
                index[file.Path] = new FileSnapshot(file.Id, file.SizeBytes, file.LastWriteUtc, file.Status, file.ProbeStatus,
                    file.ProbeStatus == ProbeStatus.Probed && file.AudioStreamCount > 0 && file.AudioCodec is null);
            }

            return Task.FromResult(index);
        }

        public Task<MediaFile?> FindFileAsync(Guid fileId, CancellationToken cancellationToken) =>
            Task.FromResult(Files.TryGetValue(fileId, out var file) ? file : null);

        public Task SaveFilesAsync(IReadOnlyList<MediaFile> files, CancellationToken cancellationToken)
        {
            foreach (var file in files)
            {
                Files[file.Id] = file;
            }

            return Task.CompletedTask;
        }

        public Task<int> MarkMissingAsync(Guid libraryId, IReadOnlyList<string> paths, CancellationToken cancellationToken)
        {
            var targets = Files.Values
                .Where(file => file.LibraryId == libraryId && paths.Contains(file.Path, StringComparer.OrdinalIgnoreCase))
                .ToList();
            foreach (var file in targets)
            {
                file.MarkMissing();
            }

            return Task.FromResult(targets.Count);
        }
    }
}
