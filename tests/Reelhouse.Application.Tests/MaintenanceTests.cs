using Reelhouse.Application.Catalog;
using Reelhouse.Application.Metadata;
using Reelhouse.Domain.Libraries;
using Reelhouse.Domain.Metadata;
using Xunit;

namespace Reelhouse.Application.Tests.Metadata;

public sealed class MaintenanceTests
{
    private static LibraryMaintenanceService Maintenance(ShowEnv env) =>
        new(new FakeLibraries(env.LibraryRows), env.Matching, env.Service);

    [Fact]
    public async Task Report_ListsUnmatchedTitles_AndTitlesMatchedMoreThanOnce()
    {
        var env = new ShowEnv();
        var movies = env.AddLibrary("Movies", LibraryKind.Movies);
        var tv = env.AddLibrary("Shows");
        var one = env.AddFile(movies, "Harbor Lights (2019).mkv");
        var two = env.AddFile(movies, "Harbor Lights (2019) 4K.mkv");
        env.AddFile(movies, "Unknown Film (2001).mkv");
        env.AddFile(tv, "Harbor Show - S01E01.mkv");
        env.AddFile(tv, "Copper Field - S01E01.mkv");
        await env.Matching.ConfirmAsync(one, movies, new MetadataCandidate("9", "Harbor Lights", 2019), CancellationToken.None);
        await env.Matching.ConfirmAsync(two, movies, new MetadataCandidate("9", "Harbor Lights", 2019), CancellationToken.None);
        await env.Service.ConfirmAsync(tv, ShowMatch.NormalizeKey("Harbor Show"), new MetadataCandidate("5", "Harbor Show", 2018), CancellationToken.None);

        var report = await Maintenance(env).BuildAsync(CancellationToken.None);

        Assert.Equal(new[] { "Unknown Film", "Copper Field" }.OrderBy(t => t), report.Unmatched.Select(u => u.Title).OrderBy(t => t));
        var duplicate = Assert.Single(report.Duplicates);
        Assert.Equal("Harbor Lights", duplicate.Title);
        Assert.False(duplicate.IsShow);
        Assert.Equal(2, duplicate.Locations.Count);
        Assert.All(duplicate.Locations, l => Assert.DoesNotContain(ShowEnv.Root, l));
    }

    [Fact]
    public async Task Hidden_MovieIsCountedAndShowsAgainWhenUnhidden()
    {
        var env = new ShowEnv();
        var movies = env.AddLibrary("Movies", LibraryKind.Movies);
        var file = env.AddFile(movies, "Harbor Lights (2019).mkv");
        await env.Matching.ConfirmAsync(file, movies, new MetadataCandidate("9", "Harbor Lights", 2019), CancellationToken.None);

        Assert.True(await env.Matching.SetHiddenAsync(file.Id, true, CancellationToken.None));
        Assert.Equal(1, (await Maintenance(env).BuildAsync(CancellationToken.None)).HiddenCount);

        Assert.True(await env.Matching.SetHiddenAsync(file.Id, false, CancellationToken.None));
        Assert.Equal(0, (await Maintenance(env).BuildAsync(CancellationToken.None)).HiddenCount);
        Assert.False(await env.Matching.SetHiddenAsync(Guid.NewGuid(), true, CancellationToken.None));
    }

    [Fact]
    public async Task HiddenShow_IsLeftOutOfLists_ButItsPageStillOpens()
    {
        var env = new ShowEnv();
        var tv = env.AddLibrary();
        env.AddFile(tv, "Harbor Show - S01E01.mkv");
        env.AddFile(tv, "Copper Field - S01E01.mkv");
        var harbor = ShowMatch.NormalizeKey("Harbor Show");
        await env.Service.ConfirmAsync(tv, harbor, new MetadataCandidate("5", "Harbor Show", 2018), CancellationToken.None);
        await env.Service.ConfirmAsync(tv, ShowMatch.NormalizeKey("Copper Field"), new MetadataCandidate("6", "Copper Field", 2019), CancellationToken.None);

        Assert.True(await env.Service.SetHiddenAsync(tv, harbor, true, CancellationToken.None));

        var page = await env.Catalog.ListShowsAsync(1, CancellationToken.None);
        var recent = await env.Catalog.RecentShowsAsync(10, CancellationToken.None);
        var years = await env.Catalog.ListYearsAsync(CancellationToken.None);
        var hiddenId = env.ShowRows.Single(r => r.Title == "Harbor Show").Id;
        Assert.Equal("Copper Field", Assert.Single(page.Items).Title);
        Assert.Equal("Copper Field", Assert.Single(recent).Title);
        Assert.Equal(new[] { 2019 }, years.ToArray());
        Assert.NotNull(await env.Catalog.FindShowAsync(hiddenId, CancellationToken.None));
    }
}
