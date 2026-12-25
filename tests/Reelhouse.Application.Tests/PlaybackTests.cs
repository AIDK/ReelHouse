using Reelhouse.Application.Metadata;
using Reelhouse.Application.Playback;
using Reelhouse.Application.Tests.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Reelhouse.Domain.Scanning;
using Xunit;

namespace Reelhouse.Application.Tests.Playback;

public sealed class PlaybackHintTests
{
    [Theory]
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", "h264", "aac")]
    [InlineData("matroska,webm", "vp9", "opus")]
    [InlineData("matroska,webm", "h264", "mp3")]
    [InlineData(null, null, null)]
    public void PlayableFiles_GetNoWarning(string? container, string? video, string? audio)
    {
        Assert.Null(PlaybackHint.For(container, video, audio, audioStreamCount: 1));
    }

    [Fact]
    public void Ac3Audio_WarnsAboutSound()
    {
        var hint = PlaybackHint.For("matroska,webm", "h264", "ac3", 1);

        Assert.NotNull(hint);
        Assert.Contains("ac3", hint!);
        Assert.Contains("without sound", hint);
    }

    [Fact]
    public void HevcVideo_AndAviContainer_AreMentioned()
    {
        var hevc = PlaybackHint.For("matroska,webm", "hevc", "aac", 1);
        var avi = PlaybackHint.For("avi", "mpeg4", "mp3", 1);

        Assert.Contains("hevc", hevc!);
        Assert.Contains("avi", avi!);
        Assert.Contains("mpeg4", avi);
    }

    [Fact]
    public void Hints_NoLongerSayConvertingIsPlanned()
    {
        Assert.DoesNotContain("planned", PlaybackHint.For("matroska,webm", "hevc", "aac", 1)!);
        Assert.DoesNotContain("planned", PlaybackHint.For("matroska,webm", "h264", "ac3", 1)!);
    }

    [Fact]
    public void AudioCodecIsIgnored_WhenThereIsNoAudioStream()
    {
        Assert.Null(PlaybackHint.For("matroska,webm", "h264", "ac3", audioStreamCount: 0));
    }
}

public sealed class PlaybackServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "reelhouse-tests", "playback");

    private readonly List<MediaFile> _files = [];
    private readonly List<MediaLibrary> _libraries = [];
    private readonly List<MetadataMatch> _matches = [];
    private readonly List<ShowMatch> _shows = [];
    private readonly List<MetadataOverride> _corrections = [];

    private PlaybackService Service() =>
        new(new FakeItems(_files), new FakeLibraries(_libraries), new FakeMovieMatches(_matches), new FakeCorrections(_corrections), new FakeShows(_shows));

    private MediaLibrary Library(LibraryKind kind)
    {
        var library = MediaLibrary.Create(Guid.NewGuid(), kind.ToString(), kind, Root, Now);
        _libraries.Add(library);
        return library;
    }

    private MediaFile File(MediaLibrary library, params string[] parts)
    {
        var file = MediaFile.Discover(Guid.NewGuid(), library.Id, Path.Combine(new[] { library.RootPath }.Concat(parts).ToArray()), 100, Now, Now);
        _files.Add(file);
        return file;
    }

    [Fact]
    public async Task ResolveSource_ReturnsThePathAndContentType_ForAPresentFile()
    {
        var file = File(Library(LibraryKind.Movies), "Copper Harbor (2019).mp4");

        var source = await Service().ResolveSourceAsync(file.Id, CancellationToken.None);

        Assert.NotNull(source);
        Assert.Equal(file.Path, source!.FullPath);
        Assert.Equal("video/mp4", source.ContentType);
    }

    [Fact]
    public async Task ResolveSource_RefusesUnknownMissingAndOutsideFiles()
    {
        var library = Library(LibraryKind.Movies);
        var missing = File(library, "Gone (2001).mkv");
        missing.MarkMissing();
        var outside = MediaFile.Discover(Guid.NewGuid(), library.Id, Path.Combine(Path.GetTempPath(), "elsewhere", "Outside.mkv"), 1, Now, Now);
        _files.Add(outside);
        var service = Service();

        Assert.Null(await service.ResolveSourceAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Null(await service.ResolveSourceAsync(missing.Id, CancellationToken.None));
        Assert.Null(await service.ResolveSourceAsync(outside.Id, CancellationToken.None));
        Assert.Null(await service.GetInfoAsync(outside.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Info_ForAMatchedMovie_UsesTheMatchTitle_AndLinksBack()
    {
        var file = File(Library(LibraryKind.Movies), "copper.harbor.2019.1080p.mkv");
        var match = MetadataMatch.Create(Guid.NewGuid(), file.Id, "tmdb", "1", MediaKind.Movie, "Copper Harbor", 2019, Now);
        _matches.Add(match);

        var info = await Service().GetInfoAsync(file.Id, CancellationToken.None);

        Assert.Equal("Copper Harbor (2019)", info!.Title);
        Assert.Equal($"/movies/{match.Id}", info.BackHref);
        Assert.Null(info.Subtitle);
    }

    [Fact]
    public async Task Info_ForAnUnmatchedMovie_FallsBackToTheFileName_AndNeverShowsAPath()
    {
        var file = File(Library(LibraryKind.Movies), "Quiet Stone (2015).mkv");

        var info = await Service().GetInfoAsync(file.Id, CancellationToken.None);

        Assert.Equal("Quiet Stone (2015)", info!.Title);
        Assert.Equal("/movies", info.BackHref);
        Assert.DoesNotContain(Root, info.Title + info.Subtitle + info.BackHref);
    }

    [Fact]
    public async Task Info_ForAnEpisode_UsesTheShowMatchAndAnEpisodeLabel()
    {
        var library = Library(LibraryKind.TvShows);
        var file = File(library, "Harbor Show - S02E03 - The Tide.mkv");
        var show = ShowMatch.Create(Guid.NewGuid(), library.Id, ShowMatch.NormalizeKey("Harbor Show"), "tmdb", "5", "Harbor Show", 2018, null, Now);
        _shows.Add(show);

        var info = await Service().GetInfoAsync(file.Id, CancellationToken.None);

        Assert.Equal("Harbor Show", info!.Title);
        Assert.Equal("S02E03 - The Tide", info.Subtitle);
        Assert.Equal($"/shows/{show.Id}", info.BackHref);
    }

    [Fact]
    public async Task Info_CarriesTheBrowserWarning()
    {
        var file = File(Library(LibraryKind.Movies), "Odd Film (2010).mkv");
        file.ApplyProbe(new ProbeResult("matroska,webm", 60, "h264", 1, 0, "dts"), Now);

        var info = await Service().GetInfoAsync(file.Id, CancellationToken.None);

        Assert.Contains("dts", info!.Warning!);
    }

    private sealed class FakeMovieMatches(List<MetadataMatch> rows) : IMetadataMatchStore
    {
        public Task<MetadataMatch?> FindAsync(Guid mediaFileId, CancellationToken cancellationToken) =>
            Task.FromResult(rows.FirstOrDefault(m => m.MediaFileId == mediaFileId));

        public Task<IReadOnlyList<MetadataMatch>> ListAsync(Guid libraryId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MetadataMatch>>(rows.ToList());

        public Task SaveAsync(MetadataMatch match, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> RemoveAsync(Guid mediaFileId, CancellationToken cancellationToken) => Task.FromResult(false);
    }
}
