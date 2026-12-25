using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class SecurityHeaderTests : IDisposable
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
    public async Task SetupPage_SetsALaxAntiforgeryCookie()
    {
        // A fresh data folder has no admin yet, so /login sends people to /setup; the form on /setup carries the cookie.
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/setup");

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), v => v.Contains("Antiforgery", StringComparison.Ordinal));
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Pages_CarryTheSecurityHeaders()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/login");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Blazor adds its own frame-ancestors policy as a second header; the app's policy is the one with default-src.
        var csp = Assert.Single(response.Headers.GetValues("Content-Security-Policy"), v => v.Contains("default-src", StringComparison.Ordinal));
        Assert.Contains("default-src 'self'", csp);
        Assert.Contains("script-src 'self'", csp);
        Assert.DoesNotContain("script-src 'self' 'unsafe", csp);
        Assert.Contains("frame-ancestors 'none'", csp);
        Assert.Contains("object-src 'none'", csp);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("same-origin", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Contains("camera=()", Assert.Single(response.Headers.GetValues("Permissions-Policy")));
    }

    [Fact]
    public async Task TheContentSecurityPolicy_NamesThisServerForWebSockets_ForSafariAndIphones()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/login");
        request.Headers.Host = "localhost:7420";

        var response = await client.SendAsync(request);

        var csp = Assert.Single(response.Headers.GetValues("Content-Security-Policy"), v => v.Contains("default-src", StringComparison.Ordinal));
        Assert.Contains("connect-src 'self' ws://localhost:7420 wss://localhost:7420;", csp);
        Assert.DoesNotContain("ws: ", csp);
    }

    [Fact]
    public async Task TheContentSecurityPolicy_CanBeSwitchedOff()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder, new Dictionary<string, string?> { ["Reelhouse:SendContentSecurityPolicy"] = "false" });
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/login");

        Assert.DoesNotContain(response.Headers.TryGetValues("Content-Security-Policy", out var policies) ? policies : [], v => v.Contains("default-src", StringComparison.Ordinal));
        Assert.True(response.Headers.Contains("X-Content-Type-Options"));
    }

    [Fact]
    public async Task OnlyTheExpectedEndpointsAllowAnonymousAccess_AndEverythingElseIsDeniedByDefault()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();
        _ = await client.GetAsync("/health");

        var authorization = factory.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value;
        Assert.NotNull(authorization.FallbackPolicy);

        var anonymous = factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => e.RoutePattern.RawText ?? string.Empty)
            .Where(route => !route.StartsWith("/_framework", StringComparison.Ordinal) && !route.StartsWith("/_blazor", StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var expected = new[]
        {
            "/account/logout", "/Error", "/forgot-password", "/health", "/login", "/not-found", "/reset-password", "/setup",
        };
        Assert.Equal(expected.OrderBy(r => r, StringComparer.OrdinalIgnoreCase), anonymous);
    }
}
