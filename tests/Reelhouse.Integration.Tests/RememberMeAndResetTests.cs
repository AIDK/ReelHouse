using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Reelhouse.Application.Security;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class RememberMeAndResetTests : IDisposable
{
    private const string ViewerName = "viewer";
    private const string ViewerPassword = "Viewer-Password-42!";
    private const string NewPassword = "Brand-New-Pass-77!";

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

    private static string AuthCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("Reelhouse.Auth=", StringComparison.Ordinal));

    [Fact]
    public async Task SignIn_WithRememberMe_IssuesPersistentCookieForThirtyDays()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);

        var (client, response) = await AuthTestHelpers.PostLoginAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword, rememberMe: true);
        using var _ = client;
        var cookie = AuthCookie(response);

        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        var expires = DateTimeOffset.Parse(cookie.Split(';').Select(p => p.Trim()).First(p => p.StartsWith("expires=", StringComparison.OrdinalIgnoreCase))[8..]);
        var days = (expires - DateTimeOffset.UtcNow).TotalDays;
        Assert.InRange(days, 29.9, 30.1);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin/libraries")).StatusCode);
    }

    [Fact]
    public async Task SignIn_WithoutRememberMe_IssuesSessionCookie()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);

        var (client, response) = await AuthTestHelpers.PostLoginAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword, rememberMe: false);
        using var _ = client;

        Assert.DoesNotContain("expires=", AuthCookie(response), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/admin/libraries")).StatusCode);
    }

    [Fact]
    public async Task ForgotPasswordAndResetPages_AreReachableWhenAnonymous()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var forgot = await client.GetAsync("/forgot-password");
        var reset = await client.GetAsync("/reset-password?user=x&token=y");

        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
    }

    [Fact]
    public async Task UsersPage_IsAdministratorOnly()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        await CreateViewerAsync(factory);

        using var anonymous = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var viewer = await AuthTestHelpers.SignInAsync(factory, ViewerName, ViewerPassword);
        using var admin = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);

        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/admin/users")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await viewer.GetAsync("/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/admin/users")).StatusCode);
    }

    [Fact]
    public async Task ResetToken_ChangesPasswordOnce()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        await CreateViewerAsync(factory);

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserAdministration>();
        var issued = await users.IssueResetTokenAsync(ViewerName, CancellationToken.None);
        Assert.True(issued.Succeeded);

        var first = await users.ResetPasswordAsync(ViewerName, issued.Token!, NewPassword, CancellationToken.None);
        var second = await users.ResetPasswordAsync(ViewerName, issued.Token!, "Another-Pass-88!", CancellationToken.None);

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);

        using var oldClient = await AuthTestHelpers.SignInAsync(factory, ViewerName, ViewerPassword);
        Assert.Equal(HttpStatusCode.Redirect, (await oldClient.GetAsync("/movies")).StatusCode);
        using var newClient = await AuthTestHelpers.SignInAsync(factory, ViewerName, NewPassword);
        Assert.Equal(HttpStatusCode.OK, (await newClient.GetAsync("/movies")).StatusCode);
    }

    [Fact]
    public async Task NewResetToken_WorksAfterAnotherScopeResetThePassword()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        await CreateViewerAsync(factory);

        // The Users page keeps one scope open for a whole Blazor circuit, while resets arrive in separate requests.
        using var adminScope = factory.Services.CreateScope();
        var adminUsers = adminScope.ServiceProvider.GetRequiredService<IUserAdministration>();
        var first = await adminUsers.IssueResetTokenAsync(ViewerName, CancellationToken.None);

        using (var requestScope = factory.Services.CreateScope())
        {
            var reset = await requestScope.ServiceProvider.GetRequiredService<IUserAdministration>()
                .ResetPasswordAsync(ViewerName, first.Token!, NewPassword, CancellationToken.None);
            Assert.True(reset.Succeeded);
        }

        var second = await adminUsers.IssueResetTokenAsync(ViewerName, CancellationToken.None);
        using var secondScope = factory.Services.CreateScope();
        var result = await secondScope.ServiceProvider.GetRequiredService<IUserAdministration>()
            .ResetPasswordAsync(ViewerName, second.Token!, "Another-Pass-88!", CancellationToken.None);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task ResetToken_WithWeakPassword_IsRejectedAndStaysUsable()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        await CreateViewerAsync(factory);

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserAdministration>();
        var issued = await users.IssueResetTokenAsync(ViewerName, CancellationToken.None);

        var weak = await users.ResetPasswordAsync(ViewerName, issued.Token!, "short", CancellationToken.None);
        var strong = await users.ResetPasswordAsync(ViewerName, issued.Token!, NewPassword, CancellationToken.None);

        Assert.False(weak.Succeeded);
        Assert.NotEmpty(weak.Errors);
        Assert.True(strong.Succeeded);
    }

    [Fact]
    public async Task NewResetToken_ReplacesTheOlderOne()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        await CreateViewerAsync(factory);

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserAdministration>();
        var older = await users.IssueResetTokenAsync(ViewerName, CancellationToken.None);
        var newer = await users.IssueResetTokenAsync(ViewerName, CancellationToken.None);

        Assert.False((await users.ResetPasswordAsync(ViewerName, older.Token!, NewPassword, CancellationToken.None)).Succeeded);
        Assert.True((await users.ResetPasswordAsync(ViewerName, newer.Token!, NewPassword, CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task ResetToken_ForAdministratorOrUnknownUser_IsRefusedWithoutRevealingWhich()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserAdministration>();

        Assert.False((await users.IssueResetTokenAsync(AuthTestHelpers.AdminUser, CancellationToken.None)).Succeeded);
        Assert.False((await users.IssueResetTokenAsync("nobody", CancellationToken.None)).Succeeded);

        var forAdmin = await users.ResetPasswordAsync(AuthTestHelpers.AdminUser, "token", NewPassword, CancellationToken.None);
        var forUnknown = await users.ResetPasswordAsync("nobody", "token", NewPassword, CancellationToken.None);
        Assert.False(forAdmin.Succeeded);
        Assert.Equal(forAdmin.Errors, forUnknown.Errors);
    }

    [Fact]
    public async Task ResetPassword_ClearsLockout()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        await CreateViewerAsync(factory);

        for (var i = 0; i < 5; i++)
        {
            (await AuthTestHelpers.SignInAsync(factory, ViewerName, "Wrong-Password-99!")).Dispose();
        }

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserAdministration>();
        Assert.True((await users.ListAsync(CancellationToken.None)).Single(u => u.UserName == ViewerName).IsLockedOut);

        var issued = await users.IssueResetTokenAsync(ViewerName, CancellationToken.None);
        Assert.True((await users.ResetPasswordAsync(ViewerName, issued.Token!, NewPassword, CancellationToken.None)).Succeeded);

        Assert.False((await users.ListAsync(CancellationToken.None)).Single(u => u.UserName == ViewerName).IsLockedOut);
    }

    [Fact]
    public async Task Header_ShowsAdminLinksOnlyToAdministrators()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        await CreateViewerAsync(factory);

        using var admin = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);
        using var viewer = await AuthTestHelpers.SignInAsync(factory, ViewerName, ViewerPassword);
        var adminHtml = await admin.GetStringAsync("/movies");
        var viewerHtml = await viewer.GetStringAsync("/movies");

        Assert.Contains("href=\"/admin/libraries\"", adminHtml);
        Assert.Contains("href=\"/admin/users\"", adminHtml);
        Assert.Contains("href=\"/movies\"", viewerHtml);
        Assert.DoesNotContain("/admin/", viewerHtml);
    }

    private static async Task CreateViewerAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserAdministration>();
        var created = await users.CreateUserAsync(ViewerName, ViewerPassword, CancellationToken.None);
        Assert.True(created.Succeeded);
    }
}
