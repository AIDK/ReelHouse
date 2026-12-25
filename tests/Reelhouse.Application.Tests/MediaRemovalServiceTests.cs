using Reelhouse.Application.Metadata;
using Reelhouse.Application.Removal;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Application.Tests.Metadata;

public sealed class MediaRemovalServiceTests
{
    [Fact]
    public async Task RemoveShow_DeletesEveryEpisodeFile_AndForgetsTheShow()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        var one = env.AddFile(library, "Harbor Show - S01E01.mkv");
        var two = env.AddFile(library, "Harbor Show - S01E02.mkv");
        var other = env.AddFile(library, "Copper Field - S01E01.mkv");
        var key = ShowMatch.NormalizeKey("Harbor Show");
        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("1", "Harbor Show", 2018), CancellationToken.None);
        env.Provider.Seasons[1] = new[] { new EpisodeCandidate(1, "Arrival", null, null, "/a.jpg") };
        await env.Episodes.SyncShowAsync(library, key, refresh: false, CancellationToken.None);

        var result = await env.Removal.RemoveShowAsync(library, key, CancellationToken.None);

        Assert.True(result.Complete);
        Assert.Equal(2, result.Removed);
        Assert.Equal(new[] { one.Path, two.Path }.OrderBy(p => p), env.Remover.Deleted.OrderBy(p => p));
        Assert.Equal(new[] { one.Id, two.Id }.OrderBy(i => i), env.RemovedRecordIds.OrderBy(i => i));
        Assert.Empty(env.ShowRows);
        Assert.Empty(env.EpisodeRows);
        Assert.Empty(env.StillFolder.Files);
        Assert.DoesNotContain(other.Path, env.Remover.Deleted);
    }

    [Fact]
    public async Task RemoveShow_KeepsRecordsOfFilesThatCouldNotBeDeleted_AndTheShowMatch()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();
        var one = env.AddFile(library, "Harbor Show - S01E01.mkv");
        var two = env.AddFile(library, "Harbor Show - S01E02.mkv");
        var key = ShowMatch.NormalizeKey("Harbor Show");
        await env.Service.ConfirmAsync(library, key, new MetadataCandidate("1", "Harbor Show", 2018), CancellationToken.None);
        env.Remover.Locked.Add(two.Path);

        var result = await env.Removal.RemoveShowAsync(library, key, CancellationToken.None);

        Assert.False(result.Complete);
        Assert.Equal(1, result.Removed);
        Assert.Equal(1, result.Failed);
        Assert.NotNull(result.Problem);
        Assert.Equal(new[] { one.Id }, env.RemovedRecordIds);
        Assert.Single(env.ShowRows);
    }

    [Fact]
    public async Task RemoveFile_DeletesAMovieAndItsMatch_ButNotOtherMovies()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        var file = env.AddFile(library, "Harbor Lights (2019).mkv");
        var other = env.AddFile(library, "Copper Field (2020).mkv");
        await env.Matching.ConfirmAsync(file, library, new MetadataCandidate("9", "Harbor Lights", 2019), CancellationToken.None);

        var result = await env.Removal.RemoveFileAsync(library, file.Id, CancellationToken.None);

        Assert.True(result.Complete);
        Assert.Equal(new[] { file.Path }, env.Remover.Deleted);
        Assert.Equal(new[] { file.Id }, env.RemovedRecordIds);
        Assert.DoesNotContain(other.Path, env.Remover.Deleted);
    }

    [Fact]
    public async Task RemoveFile_IgnoresAFileOfAnotherLibrary_AndAnUnknownId()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary("Movies", LibraryKind.Movies);
        var elsewhere = env.AddLibrary("Other movies", LibraryKind.Movies);
        var foreign = env.AddFile(elsewhere, "Harbor Lights (2019).mkv");

        var wrongLibrary = await env.Removal.RemoveFileAsync(library, foreign.Id, CancellationToken.None);
        var unknown = await env.Removal.RemoveFileAsync(library, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(0, wrongLibrary.Removed);
        Assert.Equal(0, unknown.Removed);
        Assert.Empty(env.Remover.Deleted);
        Assert.Empty(env.RemovedRecordIds);
    }

    [Fact]
    public async Task RemoveShow_ForAnUnknownShow_DoesNothing()
    {
        var env = new ShowEnv();
        var library = env.AddLibrary();

        var result = await env.Removal.RemoveShowAsync(library, "nothing here", CancellationToken.None);

        Assert.Equal(RemovalResultNotFound, result.Problem);
        Assert.Empty(env.Remover.Deleted);
    }

    private const string RemovalResultNotFound = "That item was not found.";
}
