using System.Net;
using Reelhouse.Infrastructure.Network;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class HomeNetworkTests : IDisposable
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

    [Fact]
    public void Settings_DefaultToOff_AndRoundTrip()
    {
        Assert.False(NetworkSettings.ReadHomeNetworkAccess(_dataFolder));

        NetworkSettings.WriteHomeNetworkAccess(_dataFolder, true);
        Assert.True(NetworkSettings.ReadHomeNetworkAccess(_dataFolder));

        NetworkSettings.WriteHomeNetworkAccess(_dataFolder, false);
        Assert.False(NetworkSettings.ReadHomeNetworkAccess(_dataFolder));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("")]
    public void Settings_ABrokenFileMeansOff(string content)
    {
        Directory.CreateDirectory(_dataFolder);
        File.WriteAllText(Path.Combine(_dataFolder, NetworkSettings.FileName), content);

        Assert.False(NetworkSettings.ReadHomeNetworkAccess(_dataFolder));
    }

    [Fact]
    public async Task SwitchOff_ServerAnswersAsBefore()
    {
        using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task SwitchOn_RefusesARequestWithNoPrivateClientAddress()
    {
        // The test server gives requests no client address, which counts as not private and must be refused.
        NetworkSettings.WriteHomeNetworkAccess(_dataFolder, true);
        using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
