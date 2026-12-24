using Reelhouse.Application.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests.Scanning;

public sealed class FilenameParserTests
{
    [Theory]
    [InlineData("Movie Title (2010).mkv", "Movie Title", 2010)]
    [InlineData("The.Movie.2010.1080p.BluRay.x264-GRP.mkv", "The Movie", 2010)]
    [InlineData("2001.A.Space.Odyssey.1968.1080p.mkv", "2001 A Space Odyssey", 1968)]
    [InlineData("Dr. Strange 2016.mkv", "Dr. Strange", 2016)]
    [InlineData("Some_Film_2019_720p.mp4", "Some Film", 2019)]
    public void MovieNamesAreReadInCommonStyles(string fileName, string expectedTitle, int expectedYear)
    {
        var result = FilenameParser.Parse(fileName, isTvLibrary: false);

        Assert.Equal(MediaMatchKind.Movie, result.Kind);
        Assert.Equal(expectedTitle, result.Title);
        Assert.Equal(expectedYear, result.Year);
    }

    [Fact]
    public void MovieTitleFallsBackToFolderWithYear()
    {
        var result = FilenameParser.Parse(@"Movie (2010)\movie.mkv", isTvLibrary: false);

        Assert.Equal(MediaMatchKind.Movie, result.Kind);
        Assert.Equal("Movie", result.Title);
        Assert.Equal(2010, result.Year);
    }

    [Fact]
    public void MovieWithOnlyQualityTagsNeedsMatch()
    {
        var result = FilenameParser.Parse("1080p.mkv", isTvLibrary: false);

        Assert.Equal(MediaMatchKind.NeedsMatch, result.Kind);
    }

    [Theory]
    [InlineData("Show.Name.S01E02.720p.HDTV.x264-GRP.mkv", "Show Name", 1, 2)]
    [InlineData("show name s1e2.mp4", "show name", 1, 2)]
    [InlineData("Show 1x02 Title.mkv", "Show", 1, 2)]
    [InlineData("Show - S02E10 - Some Title.mkv", "Show", 2, 10)]
    public void EpisodeMarkersAreRead(string fileName, string expectedShow, int expectedSeason, int expectedEpisode)
    {
        var result = FilenameParser.Parse(fileName, isTvLibrary: true);

        Assert.Equal(MediaMatchKind.Episode, result.Kind);
        Assert.Equal(expectedShow, result.Title, ignoreCase: true);
        Assert.Equal(expectedSeason, result.Season);
        Assert.Equal(expectedEpisode, result.Episode);
    }

    [Fact]
    public void EpisodeRangeIsRead()
    {
        var result = FilenameParser.Parse("Show.S01E01-E02.mkv", isTvLibrary: true);

        Assert.Equal(MediaMatchKind.Episode, result.Kind);
        Assert.Equal(1, result.Episode);
        Assert.Equal(2, result.EpisodeEnd);
    }

    [Fact]
    public void SeasonFolderGivesSeasonAndLeadingNumberGivesEpisode()
    {
        var result = FilenameParser.Parse(@"Show\Season 01\02 - Pilot.mkv", isTvLibrary: true);

        Assert.Equal(MediaMatchKind.Episode, result.Kind);
        Assert.Equal("Show", result.Title);
        Assert.Equal(1, result.Season);
        Assert.Equal(2, result.Episode);
        Assert.Equal("Pilot", result.EpisodeTitle);
    }

    [Fact]
    public void SpecialsFolderIsSeasonZero()
    {
        var result = FilenameParser.Parse(@"Show\Specials\03 - Behind the Scenes.mkv", isTvLibrary: true);

        Assert.Equal(MediaMatchKind.Episode, result.Kind);
        Assert.Equal(0, result.Season);
    }

    [Fact]
    public void UnreadableEpisodeNeedsMatch()
    {
        var result = FilenameParser.Parse(@"Show\random.mkv", isTvLibrary: true);

        Assert.Equal(MediaMatchKind.NeedsMatch, result.Kind);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Fact]
    public void EmptyPathNeedsMatch()
    {
        var result = FilenameParser.Parse(string.Empty, isTvLibrary: false);

        Assert.Equal(MediaMatchKind.NeedsMatch, result.Kind);
    }
}
