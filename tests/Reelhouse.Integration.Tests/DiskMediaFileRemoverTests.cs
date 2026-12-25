using Reelhouse.Infrastructure.Libraries;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>Runs the remover on real files, but only inside a throwaway folder made for each test. No real media is ever used.</summary>
public sealed class DiskMediaFileRemoverTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "reelhouse-remove-tests", Guid.NewGuid().ToString("N"));
    private readonly string _library;
    private readonly DiskMediaFileRemover _remover = new();

    public DiskMediaFileRemoverTests()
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

    private string Make(params string[] parts)
    {
        var path = Path.Combine(new[] { _library }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void Delete_RemovesTheVideoItsSidecars_AndTheFoldersLeftEmpty()
    {
        var video = Make("Harbor Show", "Season 1", "Harbor Show - S01E01.mkv");
        Make("Harbor Show", "Season 1", "Harbor Show - S01E01.srt");
        Make("Harbor Show", "Season 1", "Harbor Show - S01E01.en.forced.srt");
        Make("Harbor Show", "Season 1", "Harbor Show - S01E01-thumb.jpg");

        var result = _remover.Delete(_library, video);

        Assert.True(result.Success);
        Assert.Equal(3, result.SidecarsDeleted);
        Assert.False(Directory.Exists(Path.Combine(_library, "Harbor Show")));
        Assert.True(Directory.Exists(_library));
    }

    [Fact]
    public void Delete_LeavesOtherEpisodesAndSimilarNamesAlone()
    {
        var video = Make("Show", "Show - S01E01.mkv");
        var next = Make("Show", "Show - S01E02.mkv");
        var nextSub = Make("Show", "Show - S01E02.srt");
        var similar = Make("Show", "Show - S01E01 extra.srt");
        var notes = Make("Show", "notes.txt");

        var result = _remover.Delete(_library, video);

        Assert.True(result.Success);
        Assert.Equal(0, result.SidecarsDeleted);
        Assert.True(File.Exists(next));
        Assert.True(File.Exists(nextSub));
        Assert.True(File.Exists(similar));
        Assert.True(File.Exists(notes));
        Assert.True(Directory.Exists(Path.Combine(_library, "Show")));
    }

    [Fact]
    public void Delete_NeverRemovesTheLibraryFolder_EvenWhenItBecomesEmpty()
    {
        var video = Make("Movie (2019).mkv");

        Assert.True(_remover.Delete(_library, video).Success);

        Assert.False(File.Exists(video));
        Assert.True(Directory.Exists(_library));
    }

    [Fact]
    public void Delete_RefusesAFileOutsideTheLibrary()
    {
        var outside = Path.Combine(_root, "outside.mkv");
        File.WriteAllText(outside, "x");

        var result = _remover.Delete(_library, outside);

        Assert.False(result.Success);
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public void Delete_RefusesDotDotTricksTheLibraryFolderItselfAndRelativePaths()
    {
        var outside = Path.Combine(_root, "outside.mkv");
        File.WriteAllText(outside, "x");
        var trick = Path.Combine(_library, "..", "outside.mkv");

        Assert.False(_remover.Delete(_library, trick).Success);
        Assert.False(_remover.Delete(_library, _library).Success);
        Assert.False(_remover.Delete(_library, "relative.mkv").Success);
        Assert.False(_remover.Delete("relative", outside).Success);
        Assert.True(File.Exists(outside));
        Assert.True(Directory.Exists(_library));
    }

    [Fact]
    public void Delete_ForAFileThatIsAlreadyGone_SucceedsAndStillCleansItsSidecars()
    {
        var video = Path.Combine(_library, "Gone", "Gone (2019).mkv");
        var sub = Make("Gone", "Gone (2019).srt");

        var result = _remover.Delete(_library, video);

        Assert.True(result.Success);
        Assert.True(result.AlreadyGone);
        Assert.False(File.Exists(sub));
    }

    [Fact]
    public void Delete_LeavesAFolderThatStillHoldsOtherFiles()
    {
        var video = Make("Movie", "Movie (2019).mkv");
        var other = Make("Movie", "folder.jpg");

        Assert.True(_remover.Delete(_library, video).Success);

        Assert.True(File.Exists(other));
    }

    [Fact]
    public void Delete_RefusesAFileReachedThroughALinkedFolder()
    {
        var realFolder = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(realFolder);
        var target = Path.Combine(realFolder, "Movie.mkv");
        File.WriteAllText(target, "x");
        var link = Path.Combine(_library, "linked");
        try
        {
            Directory.CreateSymbolicLink(link, realFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return; // Links cannot be made here (no privilege); the other tests still run.
        }

        var result = _remover.Delete(_library, Path.Combine(link, "Movie.mkv"));

        Assert.False(result.Success);
        Assert.True(File.Exists(target));
    }

    [Theory]
    [InlineData("Movie", "Movie.srt", true)]
    [InlineData("Movie", "Movie.en.srt", true)]
    [InlineData("Movie", "Movie-poster.jpg", true)]
    [InlineData("Movie", "Movie.nfo", true)]
    [InlineData("Movie", "Movie 2.srt", false)]
    [InlineData("Movie", "Movies.srt", false)]
    [InlineData("Movie", "Movie.mkv", false)]
    [InlineData("Movie", "Movie.txt", false)]
    public void IsSidecarName_MatchesOnlyFilesNamedAfterTheVideo(string stem, string name, bool expected) =>
        Assert.Equal(expected, DiskMediaFileRemover.IsSidecarName(stem, name));
}
