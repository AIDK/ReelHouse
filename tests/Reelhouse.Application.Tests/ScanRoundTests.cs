using Reelhouse.Application.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests;

public sealed class ScanRoundTests
{
    private static ScanStartResult Started() => new(ScanStartKind.Started, Guid.NewGuid());

    private static ScanStartResult Busy() => new(ScanStartKind.AlreadyScanning, null);

    [Fact]
    public async Task ScansEachLibraryInTurn_WaitingForTheScanToFinishBetweenThem()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var events = new List<string>();
        var unfinishedChecks = 0;

        var started = await ScanRound.RunAsync(
            ids,
            (id, _) =>
            {
                events.Add("start " + Array.IndexOf(ids, id));
                return Task.FromResult(Started());
            },
            _ => Task.FromResult(++unfinishedChecks % 2 == 1),
            (_, _) =>
            {
                events.Add("wait");
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.Equal(2, started);
        Assert.Equal(new[] { "start 0", "wait", "start 1", "wait" }, events);
    }

    [Fact]
    public async Task WaitsWhileAScanIsAlreadyRunning_ThenStarts()
    {
        var busyAnswers = 3;
        var waits = 0;

        var started = await ScanRound.RunAsync(
            new[] { Guid.NewGuid() },
            (_, _) => Task.FromResult(busyAnswers-- > 0 ? Busy() : Started()),
            _ => Task.FromResult(false),
            (_, _) =>
            {
                waits++;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.Equal(1, started);
        Assert.Equal(3, waits);
    }

    [Fact]
    public async Task GivesUpOnALibraryThatStaysBusy_AndSkipsOneThatIsGone()
    {
        var waits = 0;
        var gone = Guid.NewGuid();

        var started = await ScanRound.RunAsync(
            new[] { gone, Guid.NewGuid() },
            (id, _) => Task.FromResult(id == gone ? new ScanStartResult(ScanStartKind.LibraryNotFound, null) : Busy()),
            _ => Task.FromResult(false),
            (_, _) =>
            {
                waits++;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.Equal(0, started);
        Assert.Equal((int)(ScanRound.MaxWait / ScanRound.PollInterval), waits);
    }
}
