using Reelhouse.Application.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests.Scanning;

/// <summary>Release-name styles seen in real libraries. Titles here are invented.</summary>
public sealed class SampleNameTests
{
    [Theory]
    [InlineData("Harbor.Lights.2026.2160p.4K.WEB.x265.10bit.AAC5.1-[YTS.GG - YTS.BZ].mkv", "Harbor Lights", 2026)]
    [InlineData(@"Night Market (2026) [2160p] [4K] [WEB] [5.1] [YTS.GG - YTS.BZ]\Night.Market.2026.2160p.WEB.x265.mkv", "Night Market", 2026)]
    [InlineData(@"Glass Lantern (2026) [1080p] [WEBRip] [x265] [10bit] [5.1] [YTS.GG - YTS.BZ]\Glass.Lantern.2026.1080p.WEBRip.mp4", "Glass Lantern", 2026)]
    [InlineData(@"Blue Tide (2025) [1080p] [WEBRip]\Blue.Tide.2025.1080p.mp4", "Blue Tide", 2025)]
    public void MovieFolderAndReleaseNamesAreRead(string relativePath, string expectedTitle, int expectedYear)
    {
        var result = FilenameParser.Parse(relativePath, isTvLibrary: false);

        Assert.Equal(MediaMatchKind.Movie, result.Kind);
        Assert.Equal(expectedTitle, result.Title);
        Assert.Equal(expectedYear, result.Year);
    }

    [Theory]
    [InlineData("Lamp.Post.2026.S01E02.1080p.x265-GRP.mkv", "Lamp Post", 1, 2, null)]
    [InlineData("Silver.Coast.S06E06.1080p.x265-GRP.mkv", "Silver Coast", 6, 6, null)]
    [InlineData("Quiet.Harbor.2024.S01E05.1080p.WEB.H264-GRP[TGx].mkv", "Quiet Harbor", 1, 5, null)]
    [InlineData("www.Example.com - Quiet.Harbor.2024.S01E03.1080p.WEB.H264-GRP.mkv", "Quiet Harbor", 1, 3, null)]
    [InlineData("www.Example.com - Quiet Harbor 2024 S01E01 Quiet Harbor The Tide 1080p AMZN WEB-DL DDP5 1 H 264-GRP.mkv", "Quiet Harbor", 1, 1, "Quiet Harbor The Tide")]
    [InlineData("www.Example.org    -    Stone.Bridge.2023.S02E03.1080p.WEB.h264-GRP.mkv", "Stone Bridge", 2, 3, null)]
    [InlineData("www.Example.org    -    Winter Rain S03E01 First Light 1080p ATVP WEB-DL DDP5 1 Atmos H 264-GRP.mkv", "Winter Rain", 3, 1, "First Light")]
    public void ShowEpisodeReleaseNamesAreRead(string fileName, string expectedShow, int expectedSeason, int expectedEpisode, string? expectedEpisodeTitle)
    {
        var result = FilenameParser.Parse(fileName, isTvLibrary: true);

        Assert.Equal(MediaMatchKind.Episode, result.Kind);
        Assert.Equal(expectedShow, result.Title, ignoreCase: true);
        Assert.Equal(expectedSeason, result.Season);
        Assert.Equal(expectedEpisode, result.Episode);
        Assert.Equal(expectedEpisodeTitle, result.EpisodeTitle);
    }

    [Fact]
    public void DotsInsideTitlesAreKeptWhenFollowedBySpace()
    {
        var result = FilenameParser.Parse("Dr. Harbor (2020).mkv", isTvLibrary: false);

        Assert.Equal("Dr. Harbor", result.Title);
    }
}
