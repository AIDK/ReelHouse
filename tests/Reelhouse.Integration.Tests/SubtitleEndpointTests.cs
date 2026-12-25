using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class SubtitleEndpointTests : IDisposable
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
            // Best effort.
        }
    }

    [Fact]
    public async Task Subtitles_RequireSignIn()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await anonymous.GetAsync($"/subtitles/{Guid.NewGuid()}/s0.vtt");

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("s0")]
    [InlineData("e1")]
    [InlineData("..%2Fs0")]
    [InlineData("s99999")]
    public async Task UnknownFilesAndOddTrackIds_AreNotFound(string trackId)
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        using var admin = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var response = await admin.GetAsync($"/subtitles/{Guid.NewGuid()}/{trackId}.vtt");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
