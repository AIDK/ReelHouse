using Reelhouse.Application.Metadata;
using Reelhouse.Application.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests.Metadata;

public sealed class MetadataTests
{
    private static readonly ParsedMedia MovieFromFileName = new(MediaMatchKind.Movie, "Harbor Lights", 2026, null, null, null, null, "Title and year read.");

    private static readonly ParsedMedia EpisodeFromFileName = new(MediaMatchKind.Episode, "Quiet Harbor", null, 1, 3, null, null, "Episode marker read.");

    [Fact]
    public void MovieNfoTitleAndYearAreRead()
    {
        const string xml = "<movie><title>Harbor Lights</title><year>2026</year></movie>";

        var result = NfoReader.Parse(xml);

        Assert.NotNull(result);
        Assert.Equal("Harbor Lights", result.Title);
        Assert.Equal(2026, result.Year);
    }

    [Fact]
    public void EpisodeNfoIsRead()
    {
        const string xml = "<episodedetails><showtitle>Quiet Harbor</showtitle><title>The Tide</title><season>1</season><episode>3</episode></episodedetails>";

        var result = NfoReader.Parse(xml);

        Assert.NotNull(result);
        Assert.Equal("Quiet Harbor", result.ShowTitle);
        Assert.Equal("The Tide", result.Title);
        Assert.Equal(1, result.Season);
        Assert.Equal(3, result.Episode);
    }

    [Fact]
    public void DtdIsRefused()
    {
        const string xml = "<!DOCTYPE movie [<!ENTITY x \"boom\">]><movie><title>&x;</title></movie>";

        Assert.Null(NfoReader.Parse(xml));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not xml at all")]
    [InlineData("<unknown><title>x</title></unknown>")]
    public void BadOrUnknownNfoIsIgnored(string xml)
    {
        Assert.Null(NfoReader.Parse(xml));
    }

    [Fact]
    public void CorrectionWinsOverNfoAndFileName()
    {
        var nfo = new LocalMetadata("From NFO", null, 2001, null, null);
        var correction = new MetadataCorrection("Hand Entered", 2020, null, null);

        var result = MetadataResolver.Resolve(MovieFromFileName, nfo, correction);

        Assert.Equal(MetadataSource.Correction, result.Source);
        Assert.Equal("Hand Entered", result.Title);
        Assert.Equal(2020, result.Year);
    }

    [Fact]
    public void NfoWinsOverFileNameWhenNoCorrection()
    {
        var nfo = new LocalMetadata("From NFO", null, 2001, null, null);

        var result = MetadataResolver.Resolve(MovieFromFileName, nfo, null);

        Assert.Equal(MetadataSource.LocalNfo, result.Source);
        Assert.Equal("From NFO", result.Title);
        Assert.Equal(2001, result.Year);
    }

    [Fact]
    public void FileNameIsUsedWithNoNfoOrCorrection()
    {
        var result = MetadataResolver.Resolve(MovieFromFileName, null, null);

        Assert.Equal(MetadataSource.Filename, result.Source);
        Assert.Equal("Harbor Lights", result.Title);
    }

    [Fact]
    public void EpisodeNfoGivesEpisodeWithShowTitle()
    {
        var nfo = new LocalMetadata("The Tide", "Quiet Harbor", null, 1, 4);

        var result = MetadataResolver.Resolve(EpisodeFromFileName, nfo, null);

        Assert.Equal(MediaMatchKind.Episode, result.Kind);
        Assert.Equal("Quiet Harbor", result.Title);
        Assert.Equal(4, result.Episode);
        Assert.Equal("The Tide", result.EpisodeTitle);
    }

    [Fact]
    public void EmptyCorrectionIsIgnored()
    {
        var result = MetadataResolver.Resolve(MovieFromFileName, null, new MetadataCorrection(" ", null, null, null));

        Assert.Equal(MetadataSource.Filename, result.Source);
    }

    [Fact]
    public void PosterAndFanartAreChosenCaseInsensitively()
    {
        var names = new[] { "notes.txt", "Folder.PNG", "backdrop.jpg" };

        Assert.Equal("Folder.PNG", LocalArtworkPicker.PickPoster(names));
        Assert.Equal("backdrop.jpg", LocalArtworkPicker.PickFanart(names));
    }

    [Fact]
    public void NoArtworkGivesNull()
    {
        Assert.Null(LocalArtworkPicker.PickPoster(new[] { "movie.mkv" }));
    }
}

public sealed class NfoExtrasTests
{
    [Fact]
    public void MovieNfo_ReadsTmdbIdPlotAndPremiereYear()
    {
        const string xml = "<movie><title>Harbor Lights</title><premiered>2019-05-04</premiered><plot>A quiet story.</plot><uniqueid type=\"tmdb\" default=\"true\">12345</uniqueid></movie>";

        var result = NfoReader.Parse(xml);

        Assert.NotNull(result);
        Assert.Equal(2019, result.Year);
        Assert.Equal("12345", result.TmdbId);
        Assert.Equal("A quiet story.", result.Overview);
    }

    [Fact]
    public void Nfo_IgnoresAnIdThatIsNotDigits()
    {
        var result = NfoReader.Parse("<movie><title>X</title><tmdbid>12; drop</tmdbid></movie>");

        Assert.NotNull(result);
        Assert.Null(result.TmdbId);
    }
}
