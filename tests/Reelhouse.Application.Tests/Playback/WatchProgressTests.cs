using Reelhouse.Application.Playback;
using Reelhouse.Application.Playback.Progress;
using Reelhouse.Domain.Playback;
using Xunit;

namespace Reelhouse.Application.Tests.Playback;

public sealed class ProgressRulesTests
{
    [Theory]
    [InlineData(0, 100, false)]
    [InlineData(89.9, 100, false)]
    [InlineData(90, 100, true)]
    [InlineData(100, 100, true)]
    [InlineData(10, 0, false)]
    public void IsWatched_FromNinetyPercent(double position, double duration, bool expected)
    {
        Assert.Equal(expected, ProgressRules.IsWatched(position, duration));
    }

    [Theory]
    [InlineData(59, 3600, false, null)]
    [InlineData(60, 3600, false, 60.0)]
    [InlineData(1800, 3600, false, 1800.0)]
    [InlineData(3300, 3600, false, null)]
    [InlineData(1800, 3600, true, null)]
    [InlineData(1800, 0, false, null)]
    public void ResumePoint_OnlyForStartedAndUnfinishedTitles(double position, double duration, bool watched, double? expected)
    {
        Assert.Equal(expected, ProgressRules.ResumePoint(position, duration, watched));
    }

    [Theory]
    [InlineData(double.NaN, 100)]
    [InlineData(10, double.NaN)]
    [InlineData(double.PositiveInfinity, 100)]
    [InlineData(10, 0)]
    [InlineData(10, -5)]
    public void Clean_RejectsValuesThatCannotBeTrusted(double position, double duration)
    {
        Assert.Null(ProgressRules.Clean(position, duration));
    }

    [Fact]
    public void Clean_KeepsThePositionInsideTheFile()
    {
        Assert.Equal((0.0, 100.0), ProgressRules.Clean(-5, 100));
        Assert.Equal((100.0, 100.0), ProgressRules.Clean(250, 100));
        Assert.Equal((42.0, 100.0), ProgressRules.Clean(42, 100));
    }

    [Theory]
    [InlineData(5, "0:05")]
    [InlineData(307, "5:07")]
    [InlineData(3600, "1:00:00")]
    [InlineData(4999.9, "1:23:19")]
    [InlineData(-3, "0:00")]
    public void Clock_FormatsMinutesAndHours(double seconds, string expected)
    {
        Assert.Equal(expected, ProgressRules.Clock(seconds));
    }
}

public sealed class WatchProgressServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);

    private sealed class FakeStore : IWatchProgressStore
    {
        public List<WatchProgress> Rows { get; } = [];

        public Task<WatchProgress?> FindAsync(string userId, Guid mediaFileId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(r => r.UserId == userId && r.MediaFileId == mediaFileId));

        public Task SaveAsync(string userId, Guid mediaFileId, double positionSeconds, double durationSeconds, bool watched, DateTime nowUtc, CancellationToken cancellationToken)
        {
            var row = Rows.FirstOrDefault(r => r.UserId == userId && r.MediaFileId == mediaFileId);
            if (row is null)
            {
                Rows.Add(WatchProgress.Create(userId, mediaFileId, positionSeconds, durationSeconds, watched, nowUtc));
            }
            else
            {
                row.Update(positionSeconds, durationSeconds, watched, nowUtc);
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<WatchProgress>> ListForFilesAsync(string userId, IReadOnlyCollection<Guid> mediaFileIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WatchProgress>>(Rows.Where(r => r.UserId == userId && mediaFileIds.Contains(r.MediaFileId)).ToList());

        public Task<IReadOnlyList<WatchProgress>> ListInProgressAsync(string userId, double minPositionSeconds, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WatchProgress>>(Rows
                .Where(r => r.UserId == userId && !r.Watched && r.PositionSeconds >= minPositionSeconds)
                .OrderByDescending(r => r.UpdatedUtc)
                .Take(take)
                .ToList());
    }

    private sealed class FakeInfo : IPlaybackInfoLookup
    {
        public Dictionary<Guid, PlaybackInfo> Files { get; } = [];

        public Task<PlaybackInfo?> GetInfoAsync(Guid fileId, CancellationToken cancellationToken) =>
            Task.FromResult(Files.GetValueOrDefault(fileId));
    }

    private sealed class ManualTime(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Current { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => Current;
    }

    private static (WatchProgressService Service, FakeStore Store, FakeInfo Info, ManualTime Time) Make()
    {
        var store = new FakeStore();
        var info = new FakeInfo();
        var time = new ManualTime(Now);
        return (new WatchProgressService(store, info, time), store, info, time);
    }

    private static Guid AddFile(FakeInfo info, string title, double? duration = 3600, string? subtitle = null, Guid? poster = null)
    {
        var id = Guid.NewGuid();
        info.Files[id] = new PlaybackInfo(id, title, subtitle, null, "/movies", duration, PosterMatchId: poster);
        return id;
    }

    [Fact]
    public async Task ContinueWatching_WithAFilter_SkipsOtherTitlesWithoutLosingItsOwnToTheLimit()
    {
        var store = new FakeStore();
        var info = new FakeInfo();
        var wanted = Guid.NewGuid();
        store.Rows.Add(WatchProgress.Create("u", wanted, 600, 3600, false, Now.UtcDateTime.AddDays(-9)));
        for (var i = 0; i < 40; i++)
        {
            store.Rows.Add(WatchProgress.Create("u", Guid.NewGuid(), 600, 3600, false, Now.UtcDateTime));
        }

        info.Files[wanted] = new PlaybackInfo(wanted, "Harbor Lights", null, null, "/movies", 3600);
        var service = new WatchProgressService(store, info, new ManualTime(Now));

        var items = await service.ContinueWatchingAsync("u", id => id == wanted, CancellationToken.None);

        Assert.Equal(wanted, Assert.Single(items).FileId);
    }

    [Fact]
    public async Task Save_StoresThePositionAgainstTheAccount_AndMarksWatchedAtNinetyPercent()
    {
        var (service, store, info, _) = Make();
        var file = AddFile(info, "Harbor Lights");

        await service.SaveAsync("ann", file, 1200, 0, CancellationToken.None);
        Assert.False(store.Rows.Single().Watched);
        Assert.Equal(1200, store.Rows.Single().PositionSeconds);

        await service.SaveAsync("ann", file, 3300, 0, CancellationToken.None);
        Assert.True(store.Rows.Single().Watched);
    }

    [Fact]
    public async Task Save_UsesTheServersDuration_NotTheBrowsers()
    {
        var (service, store, info, _) = Make();
        var file = AddFile(info, "Harbor Lights", duration: 3600);

        await service.SaveAsync("ann", file, 100, durationHint: 99999, CancellationToken.None);

        Assert.Equal(3600, store.Rows.Single().DurationSeconds);
    }

    [Fact]
    public async Task Save_FallsBackToTheBrowsersDuration_WhenTheFileHasNone()
    {
        var (service, store, info, _) = Make();
        var file = AddFile(info, "Harbor Lights", duration: null);

        await service.SaveAsync("ann", file, 100, durationHint: 5000, CancellationToken.None);

        Assert.Equal(5000, store.Rows.Single().DurationSeconds);
    }

    [Fact]
    public async Task Save_IgnoresUnknownFilesAnonymousCallersAndNonsense()
    {
        var (service, store, info, _) = Make();
        var file = AddFile(info, "Harbor Lights");

        await service.SaveAsync("ann", Guid.NewGuid(), 100, 100, CancellationToken.None);
        await service.SaveAsync("", file, 100, 100, CancellationToken.None);
        await service.SaveAsync("ann", file, double.NaN, 100, CancellationToken.None);
        await service.SaveAsync("ann", file, double.PositiveInfinity, 0, CancellationToken.None);

        Assert.Empty(store.Rows);
    }

    [Fact]
    public async Task ReplayingAWatchedTitle_KeepsItWatched_UntilItIsMarkedUnwatched()
    {
        var (service, store, info, _) = Make();
        var file = AddFile(info, "Harbor Lights");
        await service.SaveAsync("ann", file, 3500, 0, CancellationToken.None);

        await service.SaveAsync("ann", file, 8, 0, CancellationToken.None);

        Assert.True(store.Rows.Single().Watched);
        Assert.Empty(await service.ContinueWatchingAsync("ann", CancellationToken.None));

        await service.SetWatchedAsync("ann", file, false, CancellationToken.None);
        await service.SaveAsync("ann", file, 900, 0, CancellationToken.None);

        Assert.False(store.Rows.Single().Watched);
        Assert.Equal(900, await service.GetResumeAsync("ann", file, CancellationToken.None));
    }

    [Fact]
    public async Task Save_KeepsTheEndOfTheFile_AsTheLargestPosition()
    {
        var (service, store, info, _) = Make();
        var file = AddFile(info, "Harbor Lights", duration: 100);

        await service.SaveAsync("ann", file, 5000, 0, CancellationToken.None);

        Assert.Equal(100, store.Rows.Single().PositionSeconds);
        Assert.True(store.Rows.Single().Watched);
    }

    [Fact]
    public async Task Accounts_DoNotSeeEachOthersProgress()
    {
        var (service, _, info, _) = Make();
        var file = AddFile(info, "Harbor Lights");
        await service.SaveAsync("ann", file, 1200, 0, CancellationToken.None);

        Assert.Equal(1200, await service.GetResumeAsync("ann", file, CancellationToken.None));
        Assert.Null(await service.GetResumeAsync("bob", file, CancellationToken.None));
        Assert.Empty(await service.ContinueWatchingAsync("bob", CancellationToken.None));
        Assert.Empty(await service.GetMarksAsync("bob", new[] { file }, CancellationToken.None));
    }

    [Fact]
    public async Task Resume_IsOfferedOnlyForStartedUnfinishedTitles()
    {
        var (service, _, info, _) = Make();
        var started = AddFile(info, "A");
        var barely = AddFile(info, "B");
        var finished = AddFile(info, "C");
        await service.SaveAsync("ann", started, 600, 0, CancellationToken.None);
        await service.SaveAsync("ann", barely, 20, 0, CancellationToken.None);
        await service.SaveAsync("ann", finished, 3500, 0, CancellationToken.None);

        Assert.Equal(600, await service.GetResumeAsync("ann", started, CancellationToken.None));
        Assert.Null(await service.GetResumeAsync("ann", barely, CancellationToken.None));
        Assert.Null(await service.GetResumeAsync("ann", finished, CancellationToken.None));
    }

    [Fact]
    public async Task MarkWatched_ThenUnwatched_ClearsTheResumePoint()
    {
        var (service, _, info, _) = Make();
        var file = AddFile(info, "Harbor Lights");
        await service.SaveAsync("ann", file, 1200, 0, CancellationToken.None);

        await service.SetWatchedAsync("ann", file, true, CancellationToken.None);
        var watched = await service.GetMarkAsync("ann", file, CancellationToken.None);
        Assert.True(watched!.Watched);
        Assert.Equal(1.0, watched.Fraction);
        Assert.Null(await service.GetResumeAsync("ann", file, CancellationToken.None));

        await service.SetWatchedAsync("ann", file, false, CancellationToken.None);
        var unwatched = await service.GetMarkAsync("ann", file, CancellationToken.None);
        Assert.False(unwatched!.Watched);
        Assert.Equal(0.0, unwatched.Fraction);
        Assert.Null(await service.GetResumeAsync("ann", file, CancellationToken.None));
    }

    [Fact]
    public async Task Marks_ListOnlyFilesWithWatchedOrStartedState()
    {
        var (service, _, info, _) = Make();
        var started = AddFile(info, "A");
        var untouched = AddFile(info, "B");
        await service.SaveAsync("ann", started, 1200, 0, CancellationToken.None);

        var marks = await service.GetMarksAsync("ann", new[] { started, untouched, Guid.Empty }, CancellationToken.None);

        Assert.Single(marks);
        Assert.InRange(marks[started].Fraction, 0.33, 0.34);
    }

    [Fact]
    public async Task ContinueWatching_ListsStartedUnfinishedTitles_MostRecentFirst_WithNamesAndPosters()
    {
        var (service, _, info, time) = Make();
        var poster = Guid.NewGuid();
        var movie = AddFile(info, "Harbor Lights (2019)", poster: poster);
        var episode = AddFile(info, "Night Show", subtitle: "S01E08 - Dirt and Stars", poster: Guid.NewGuid());
        var finished = AddFile(info, "Done");
        await service.SaveAsync("ann", movie, 600, 0, CancellationToken.None);
        time.Current = Now.AddMinutes(5);
        await service.SaveAsync("ann", episode, 900, 0, CancellationToken.None);
        time.Current = Now.AddMinutes(6);
        await service.SaveAsync("ann", finished, 3500, 0, CancellationToken.None);

        var items = await service.ContinueWatchingAsync("ann", CancellationToken.None);

        Assert.Equal(new[] { episode, movie }, items.Select(i => i.FileId).ToArray());
        Assert.Equal("S01E08 - Dirt and Stars", items[0].Subtitle);
        Assert.Equal("Resume from 15:00", items[0].ResumeLabel);
        Assert.Equal(poster, items[1].PosterMatchId);
    }

    [Fact]
    public async Task ContinueWatching_SkipsFilesThatAreGone_AndStopsAtTwelve()
    {
        var (service, _, info, time) = Make();
        var gone = AddFile(info, "Gone");
        await service.SaveAsync("ann", gone, 600, 0, CancellationToken.None);
        info.Files.Remove(gone);
        for (var i = 0; i < 15; i++)
        {
            time.Current = Now.AddMinutes(i + 1);
            await service.SaveAsync("ann", AddFile(info, $"Title {i}"), 600, 0, CancellationToken.None);
        }

        var items = await service.ContinueWatchingAsync("ann", CancellationToken.None);

        Assert.Equal(WatchProgressService.ContinueCount, items.Count);
        Assert.DoesNotContain(items, i => i.Title == "Gone");
        Assert.Equal("Title 14", items[0].Title);
    }
}
