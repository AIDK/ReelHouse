using System.Net;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class BrowsePagesTests : IDisposable
{
    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "reelhouse-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dataFolder))
            {
                Directory.Delete(_dataFolder, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best effort: SQLite may still hold the file briefly on Windows.
        }
    }

    [Theory]
    [InlineData("/movies?year=abc")]
    [InlineData("/movies?decade=abc&q=%25&genre=x&sort=rating")]
    [InlineData("/movies?page=abc")]
    [InlineData("/movies?page=-5&sort=bogus")]
    [InlineData("/shows?year=abc")]
    [InlineData("/shows?page=abc")]
    [InlineData("/shows?page=999&year=99999999999")]
    public async Task BrowsePages_WithOddQueryValues_StillRender(string url)
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        using var admin = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var response = await admin.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
