using System.Net;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class StartupTests : IDisposable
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
    public async Task Health_ReturnsHealthy()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", body);
    }

    [Fact]
    public async Task UnknownRoute_ForSignedInUser_Returns404WithoutStackTrace()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var response = await client.GetAsync("/no-such-page");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Page not found", html);
        Assert.DoesNotContain("Exception", html);
        Assert.DoesNotContain(_dataFolder, html);
    }

    [Fact]
    public async Task UnknownRoute_ForAnonymousUser_DoesNotRevealPages()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });

        var response = await client.GetAsync("/no-such-page");

        // Default deny: an anonymous request is sent to sign-in rather than told what exists.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/login", response.Headers.Location?.ToString() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_CreatesAndMigratesDatabaseInDataFolder()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();
        await client.GetAsync("/health");

        var databasePath = Path.Combine(_dataFolder, "reelhouse.db");
        Assert.True(File.Exists(databasePath));

        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'AppSettings';";
        var tableCount = Convert.ToInt32(await command.ExecuteScalarAsync());

        Assert.Equal(1, tableCount);
    }

    [Fact]
    public async Task Restart_OnExistingDatabase_StartsAgain()
    {
        await using (var first = new ReelhouseWebFactory(_dataFolder))
        using (var client = first.CreateClient())
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        }

        await using var second = new ReelhouseWebFactory(_dataFolder);
        using var secondClient = second.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await secondClient.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public void CommonPort_FailsToStart()
    {
        using var factory = new ReelhouseWebFactory(_dataFolder, new Dictionary<string, string?>
        {
            ["Reelhouse:Port"] = "8080",
        });

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }
}
