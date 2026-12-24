using System.Net;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class StaticAssetsTests : IDisposable
{
    private readonly string _dataFolder = Path.Combine(
        Path.GetTempPath(),
        "reelhouse-tests",
        Guid.NewGuid().ToString("N"));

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

    [Fact]
    public async Task WatchScript_NeverTrustsTheBrowserForDolbyAudio()
    {
        // Some Chrome installs report Dolby (ac-3, ec-3) as playable and then output silence.
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/js/watch.js");
        var script = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("reelhouseWatch", script);
        Assert.DoesNotContain("'ec-3'", script);
        Assert.DoesNotContain("'ac-3'", script);
    }

    [Fact]
    public async Task BlazorScript_IsServed_InProduction()
    {
        // Regression: in Production the framework script was not served, so interactive forms posted without JavaScript and failed with 400.
        await using var factory = new ReelhouseWebFactory(_dataFolder)
            .WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/_framework/blazor.web.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("javascript", response.Content.Headers.ContentType?.MediaType ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }
}
