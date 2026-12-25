using Reelhouse.Domain.Metadata;
using Reelhouse.Infrastructure.Metadata;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>Reads invented NFO and picture files in a throwaway folder. No real media is used.</summary>
public sealed class LocalSourcesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "reelhouse-local-tests", Guid.NewGuid().ToString("N"));
    private readonly string _library;
    private readonly LocalMetadataReader _meta = new();
    private readonly LocalArtworkReader _art = new();

    public LocalSourcesTests()
    {
        _library = Path.Combine(_root, "library");
        Directory.CreateDirectory(_library);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Make(string content, params string[] parts)
    {
        var path = Path.Combine(new[] { _library }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public async Task Movie_ReadsTheNfoNextToTheFile()
    {
        var video = Make("x", "Harbor Lights (2019)", "Harbor Lights.mkv");
        Make("<movie><title>Harbor Lights</title><year>2019</year><tmdbid>55</tmdbid></movie>", "Harbor Lights (2019)", "Harbor Lights.nfo");

        var result = await _meta.ReadMovieAsync(_library, video, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("55", result.TmdbId);
    }

    [Fact]
    public async Task Show_UsesTvshowNfoInTheShowFolder_ButNeverOneInTheLibraryRoot()
    {
        var episode = Make("x", "Harbor Show", "Season 1", "Harbor Show - S01E01.mkv");
        Make("<tvshow><title>Wrong</title></tvshow>", "tvshow.nfo");

        Assert.Null(await _meta.ReadShowAsync(_library, episode, CancellationToken.None));

        Make("<tvshow><title>Harbor Show</title><year>2018</year></tvshow>", "Harbor Show", "tvshow.nfo");

        var result = await _meta.ReadShowAsync(_library, episode, CancellationToken.None);

        Assert.Equal("Harbor Show", result?.Title);
    }

    [Fact]
    public async Task Nfo_OversizedFileIsSkipped()
    {
        var video = Make("x", "Big.mkv");
        Make("<movie><title>" + new string('a', 1_100_000) + "</title></movie>", "Big.nfo");

        Assert.Null(await _meta.ReadMovieAsync(_library, video, CancellationToken.None));
    }

    [Fact]
    public async Task Artwork_MovieFindsItsOwnPictureThenFolderPoster()
    {
        var video = Make("x", "Harbor Lights", "Harbor Lights.mkv");
        Make("folder-picture", "Harbor Lights", "folder.jpg");
        Make("own-picture", "Harbor Lights", "Harbor Lights-poster.jpg");
        Make("fanart-picture", "Harbor Lights", "fanart.png");

        var poster = await _art.ReadAsync(_library, video, ArtworkKind.Poster, false, CancellationToken.None);
        var backdrop = await _art.ReadAsync(_library, video, ArtworkKind.Backdrop, false, CancellationToken.None);

        Assert.Equal("own-picture", System.Text.Encoding.UTF8.GetString(poster!));
        Assert.Equal("fanart-picture", System.Text.Encoding.UTF8.GetString(backdrop!));
    }

    [Fact]
    public async Task Artwork_ShowSearchesUpwardButNotInTheLibraryRoot()
    {
        var episode = Make("x", "Harbor Show", "Season 1", "Harbor Show - S01E01.mkv");
        Make("root-picture", "poster.jpg");

        Assert.Null(await _art.ReadAsync(_library, episode, ArtworkKind.Poster, true, CancellationToken.None));

        Make("show-picture", "Harbor Show", "poster.jpg");

        var found = await _art.ReadAsync(_library, episode, ArtworkKind.Poster, true, CancellationToken.None);

        Assert.Equal("show-picture", System.Text.Encoding.UTF8.GetString(found!));
    }

    [Fact]
    public async Task Artwork_MovieDoesNotUseAPictureFromTheLibraryRoot()
    {
        var video = Make("x", "Loose Movie.mkv");
        Make("root-picture", "poster.jpg");

        Assert.Null(await _art.ReadAsync(_library, video, ArtworkKind.Poster, false, CancellationToken.None));
    }

    [Fact]
    public async Task Artwork_OversizedAndEmptyPicturesAreSkipped()
    {
        var video = Make("x", "M", "M.mkv");
        File.WriteAllBytes(Path.Combine(_library, "M", "poster.jpg"), new byte[LocalArtworkReader.MaxFileBytes + 1]);
        File.WriteAllBytes(Path.Combine(_library, "M", "folder.jpg"), []);

        Assert.Null(await _art.ReadAsync(_library, video, ArtworkKind.Poster, false, CancellationToken.None));
    }
}
