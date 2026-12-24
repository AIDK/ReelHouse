using Microsoft.Extensions.DependencyInjection;
using Reelhouse.Application.Libraries;
using Reelhouse.Domain.Libraries;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class LibraryTests : IDisposable
{
    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "reelhouse-tests", Guid.NewGuid().ToString("N"));
    private readonly string _mediaFolder = Path.Combine(Path.GetTempPath(), "reelhouse-media-fixtures", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (var folder in new[] { _dataFolder, _mediaFolder })
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
            catch (IOException)
            {
                // Best effort on Windows.
            }
        }
    }

    [Fact]
    public async Task AddThenRemove_LeavesMediaFilesUntouched()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        Directory.CreateDirectory(_mediaFolder);
        var mediaFile = Path.Combine(_mediaFolder, "fixture.txt");
        await File.WriteAllTextAsync(mediaFile, "original content");

        using var scope = factory.Services.CreateScope();
        var libraries = scope.ServiceProvider.GetRequiredService<LibraryService>();

        var added = await libraries.AddAsync("Films", LibraryKind.Movies, _mediaFolder, CancellationToken.None);
        Assert.True(added.Succeeded);

        var listed = await libraries.ListAsync(CancellationToken.None);
        Assert.Single(listed);

        var removed = await libraries.RemoveAsync(listed[0].Id, CancellationToken.None);
        Assert.True(removed);
        Assert.Empty(await libraries.ListAsync(CancellationToken.None));

        Assert.True(File.Exists(mediaFile));
        Assert.Equal("original content", await File.ReadAllTextAsync(mediaFile));
    }

    [Fact]
    public async Task Add_FolderOverlappingDataFolder_IsRejected()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var scope = factory.Services.CreateScope();
        var libraries = scope.ServiceProvider.GetRequiredService<LibraryService>();

        var result = await libraries.AddAsync("Data", LibraryKind.Movies, _dataFolder, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Empty(await libraries.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Add_OverlappingExistingLibrary_IsRejected()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        Directory.CreateDirectory(Path.Combine(_mediaFolder, "Kids"));

        using var scope = factory.Services.CreateScope();
        var libraries = scope.ServiceProvider.GetRequiredService<LibraryService>();

        Assert.True((await libraries.AddAsync("Films", LibraryKind.Movies, _mediaFolder, CancellationToken.None)).Succeeded);

        var child = await libraries.AddAsync("Kids", LibraryKind.Movies, Path.Combine(_mediaFolder, "Kids"), CancellationToken.None);

        Assert.False(child.Succeeded);
        Assert.Single(await libraries.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Add_NetworkPath_IsRejected()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var scope = factory.Services.CreateScope();
        var libraries = scope.ServiceProvider.GetRequiredService<LibraryService>();

        var result = await libraries.AddAsync("NAS", LibraryKind.Movies, @"\\NAS\Movies", CancellationToken.None);

        Assert.False(result.Succeeded);
    }
}
