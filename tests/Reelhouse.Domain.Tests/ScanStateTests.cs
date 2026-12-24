using Reelhouse.Domain.Scanning;
using Xunit;

namespace Reelhouse.Domain.Tests.Scanning;

public sealed class ScanStateTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void JobMovesForwardToCompleted()
    {
        var job = ScanJob.Create(Guid.NewGuid(), Guid.NewGuid(), Now);

        job.Start(Now);
        job.Complete(Now);

        Assert.Equal(ScanStatus.Completed, job.Status);
        Assert.True(job.IsFinished);
    }

    [Fact]
    public void CompleteFromQueuedIsRejected()
    {
        var job = ScanJob.Create(Guid.NewGuid(), Guid.NewGuid(), Now);

        Assert.Throws<InvalidOperationException>(() => job.Complete(Now));
    }

    [Fact]
    public void CancelledJobCannotBeCancelledAgain()
    {
        var job = ScanJob.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        job.Cancel(Now);

        Assert.Throws<InvalidOperationException>(() => job.Cancel(Now));
    }

    [Fact]
    public void QueuedAndRunningJobsCanBeMarkedInterrupted()
    {
        var queued = ScanJob.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        queued.MarkInterrupted(Now);
        Assert.Equal(ScanStatus.Interrupted, queued.Status);

        var running = ScanJob.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        running.Start(Now);
        running.MarkInterrupted(Now);
        Assert.Equal(ScanStatus.Interrupted, running.Status);
    }

    [Fact]
    public void ProbeErrorIsTruncated()
    {
        var file = MediaFile.Discover(Guid.NewGuid(), Guid.NewGuid(), Path.Combine(Path.GetTempPath(), "a.mkv"), 1, Now, Now);

        file.MarkProbeFailed(new string('x', 2000), Now);

        Assert.Equal(MediaFile.MaxProbeErrorLength, file.ProbeError!.Length);
        Assert.Equal(ProbeStatus.ProbeFailed, file.ProbeStatus);
    }

    [Fact]
    public void ApplyProbe_StoresTheAudioCodec_AndAProbedFileWithoutOneIsProbedAgainOnce()
    {
        var path = Path.Combine(Path.GetTempPath(), "b.mkv");
        var file = MediaFile.Discover(Guid.NewGuid(), Guid.NewGuid(), path, 1, Now, Now);
        file.ApplyProbe(new ProbeResult("matroska", 1, "h264", 1, 0), Now);
        Assert.True(file.NeedsProbe(1, Now));

        file.ApplyProbe(new ProbeResult("matroska", 1, "h264", 1, 0, "aac"), Now);

        Assert.Equal("aac", file.AudioCodec);
        Assert.False(file.NeedsProbe(1, Now));
    }

    [Fact]
    public void AFileWithNoAudioStreamsIsNotProbedAgainForTheCodec()
    {
        var file = MediaFile.Discover(Guid.NewGuid(), Guid.NewGuid(), Path.Combine(Path.GetTempPath(), "c.mkv"), 1, Now, Now);
        file.ApplyProbe(new ProbeResult("matroska", 1, "h264", 0, 0), Now);

        Assert.False(file.NeedsProbe(1, Now));
    }

    [Fact]
    public void ChangedSizeResetsProbe()
    {
        var file = MediaFile.Discover(Guid.NewGuid(), Guid.NewGuid(), Path.Combine(Path.GetTempPath(), "a.mkv"), 1, Now, Now);
        file.ApplyProbe(new ProbeResult("matroska", 1, "h264", 1, 0), Now);

        file.Observe(2, Now, Now);

        Assert.Equal(ProbeStatus.NotProbed, file.ProbeStatus);
        Assert.True(file.NeedsProbe(2, Now));
    }

    [Fact]
    public void RelativePathIsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            MediaFile.Discover(Guid.NewGuid(), Guid.NewGuid(), @"movies\a.mkv", 1, Now, Now));
    }
}
