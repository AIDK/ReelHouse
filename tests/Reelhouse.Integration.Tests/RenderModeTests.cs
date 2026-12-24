using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Reelhouse.Integration.Tests;

/// <summary>
/// Sign-in, setup and reset pages are excluded from interactive routing, so they must be served as plain
/// pages; every other page keeps the interactive circuit.
/// </summary>
public sealed class RenderModeTests : IDisposable
{
    private const string InteractiveMarker = "<!--Blazor:";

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
    public async Task LoginForgotAndResetPages_AreNotInteractive()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        foreach (var path in new[] { "/login", "/forgot-password", "/reset-password?user=x&token=y" })
        {
            var response = await client.GetAsync(path);
            var html = await response.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.DoesNotContain(InteractiveMarker, html);
        }
    }

    [Fact]
    public async Task SetupPage_BeforeAnyAdministrator_IsNotInteractive()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var html = await client.GetStringAsync("/setup");

        Assert.DoesNotContain(InteractiveMarker, html);
    }

    [Fact]
    public async Task OrdinaryPages_StayInteractive()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        var html = await client.GetStringAsync("/movies");

        Assert.Contains(InteractiveMarker, html);
    }
}
