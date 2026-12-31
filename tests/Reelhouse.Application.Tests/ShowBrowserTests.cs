using Reelhouse.Application.Catalog;
using Reelhouse.Application.Metadata;
using Reelhouse.Application.Playback.Progress;
using Xunit;

namespace Reelhouse.Application.Tests;

public sealed class ShowBrowserTests
{
    private static readonly DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    private static EpisodeEntry Episode(int season, int number, int ageDays = 100) =>
        new(season, number, null, null, Guid.NewGuid(), FirstSeenUtc: Now.AddDays(-ageDays));

    private static ShowEntry Show(string title, int? year, double? rating, params EpisodeEntry[] episodes) => new(
        new ShowTitle(Guid.NewGuid(), Guid.NewGuid(), title, year, null, false, false, episodes.Length, 1, Now, ["Drama"], rating),
        episodes,
        Now);

    private static Dictionary<Guid, ProgressMark> Marks(params (EpisodeEntry Episode, bool Watched, double Fraction)[] rows) =>
        rows.ToDictionary(r => r.Episode.FileId, r => new ProgressMark(r.Watched, r.Fraction, Now));

    [Fact]
    public void FindNext_GoesFromStartToNextToResumeToRewatch()
    {
        var one = Episode(1, 1);
        var two = Episode(1, 2);
        var episodes = new[] { one, two };

        Assert.Equal((one, NextKind.Start), Pick(episodes, Marks()));
        Assert.Equal((two, NextKind.Next), Pick(episodes, Marks((one, true, 1))));
        Assert.Equal((two, NextKind.Resume), Pick(episodes, Marks((two, false, 0.4))));
        Assert.Equal((one, NextKind.Rewatch), Pick(episodes, Marks((one, true, 1), (two, true, 1))));
        Assert.Null(ShowBrowser.FindNext([], Marks()));
    }

    [Fact]
    public void FindNext_LeavesSpecialsUntilAfterTheSeasons()
    {
        var special = Episode(0, 1);
        var first = Episode(1, 1);

        Assert.Equal((first, NextKind.Start), Pick([special, first], Marks()));
        Assert.Equal((special, NextKind.Next), Pick([special, first], Marks((first, true, 1))));
    }

    [Fact]
    public void PlayLabel_NamesTheEpisode_ExceptWhenWatchingAgain()
    {
        var episode = Episode(2, 4);

        Assert.Equal("Play next S2 · E4", ShowBrowser.PlayLabel(new NextUp(episode, NextKind.Next)));
        Assert.Equal("Resume S2 · E4", ShowBrowser.PlayLabel(new NextUp(episode, NextKind.Resume)));
        Assert.Equal("Watch again", ShowBrowser.PlayLabel(new NextUp(episode, NextKind.Rewatch)));
    }

    [Fact]
    public void Standing_CountsWatchedAndNewEpisodes_AndSeasons()
    {
        var one = Episode(1, 1);
        var two = Episode(1, 2);
        var fresh = Episode(2, 1, ageDays: 3);
        var entry = Show("Harbor Show", 2024, null, one, two, fresh);
        var marks = Marks((one, true, 1), (two, false, 0.5));

        var standing = ShowBrowser.Standing(entry, marks, Now);

        Assert.Equal(1, standing.Watched);
        Assert.Equal(1, standing.NewEpisodes);
        Assert.True(standing.InProgress);
        Assert.False(standing.Finished);
        Assert.Equal(
            new[] { new SeasonProgress(1, 2, 1), new SeasonProgress(2, 1, 0) },
            ShowBrowser.Seasons(entry, marks).ToArray());
    }

    [Fact]
    public void Apply_FiltersByDecade_AndSortsByRating()
    {
        var shows = new[]
        {
            ShowBrowser.Standing(Show("Old", 1998, 9.0, Episode(1, 1)), Marks(), Now),
            ShowBrowser.Standing(Show("Low", 2021, 6.0, Episode(1, 1)), Marks(), Now),
            ShowBrowser.Standing(Show("High", 2024, 8.0, Episode(1, 1)), Marks(), Now),
        };

        var found = ShowBrowser.Apply(shows, BrowseQuery.Parse(null, null, "rating", null, 2020));

        Assert.Equal(new[] { "High", "Low" }, found.Select(s => s.Show.Title).ToArray());
        Assert.Equal(new[] { 2020, 1990 }, ShowBrowser.Decades(shows).ToArray());
    }

    private static (EpisodeEntry, NextKind) Pick(IEnumerable<EpisodeEntry> episodes, IReadOnlyDictionary<Guid, ProgressMark> marks)
    {
        var next = ShowBrowser.FindNext(episodes, marks)!;
        return (next.Episode, next.Kind);
    }
}
