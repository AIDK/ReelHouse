using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Reelhouse.Application.Security;
using Xunit;

namespace Reelhouse.Integration.Tests;

public sealed class AuthenticationTests : IDisposable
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
    public async Task Login_FormLoadedBeforeSigningIn_StillWorksAfterTheBrowserBecameSignedIn()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // The phone loads the form while signed out, then its sign-in state changes before the form is sent.
        var staleForm = AuthTestHelpers.ReadHiddenFields(await client.GetStringAsync("/login"));
        var freshForm = AuthTestHelpers.ReadHiddenFields(await client.GetStringAsync("/login"));
        freshForm["Input.UserName"] = AuthTestHelpers.AdminUser;
        freshForm["Input.Password"] = AuthTestHelpers.AdminPassword;
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/login", new FormUrlEncodedContent(freshForm))).StatusCode);

        staleForm["Input.UserName"] = AuthTestHelpers.AdminUser;
        staleForm["Input.Password"] = AuthTestHelpers.AdminPassword;
        var response = await client.PostAsync("/login", new FormUrlEncodedContent(staleForm));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task Home_WhenAnonymous_RedirectsToLogin()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });

        var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/login", response.Headers.Location?.ToString() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Libraries_WhenAnonymous_RedirectsToLogin()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });

        var response = await client.GetAsync("/admin/libraries");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/login", response.Headers.Location?.ToString() ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Setup_BeforeAnyAdministrator_ShowsForm()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/setup");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Create the administrator account", html);
    }

    [Fact]
    public async Task Setup_AfterAdministratorExists_ReturnsNotFound()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/setup");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Setup_SecondAdministrator_IsRejected()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);

        using var scope = factory.Services.CreateScope();
        var setup = scope.ServiceProvider.GetRequiredService<IAdministratorSetup>();
        var second = await setup.CreateFirstAdministratorAsync("other", AuthTestHelpers.AdminPassword, CancellationToken.None);

        Assert.Equal(AdministratorSetupStatus.AlreadyCompleted, second.Status);
    }

    [Fact]
    public async Task Setup_AFourCharacterPasswordWithNoMixedCharacters_IsAccepted()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);

        using var scope = factory.Services.CreateScope();
        var setup = scope.ServiceProvider.GetRequiredService<IAdministratorSetup>();
        var result = await setup.CreateFirstAdministratorAsync(AuthTestHelpers.AdminUser, "abcd", CancellationToken.None);

        Assert.Equal(AdministratorSetupStatus.Created, result.Status);
    }

    [Fact]
    public async Task Setup_WeakPassword_IsRejectedAndSetupStaysOpen()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);

        using (var scope = factory.Services.CreateScope())
        {
            var setup = scope.ServiceProvider.GetRequiredService<IAdministratorSetup>();
            var weak = await setup.CreateFirstAdministratorAsync(AuthTestHelpers.AdminUser, "abc", CancellationToken.None);
            Assert.Equal(AdministratorSetupStatus.Invalid, weak.Status);
        }

        using var check = factory.Services.CreateScope();
        var checker = check.ServiceProvider.GetRequiredService<IAdministratorSetup>();
        Assert.True(await checker.IsSetupRequiredAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SignIn_WithValidCredentials_OpensLibraries()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);

        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);
        var response = await client.GetAsync("/admin/libraries");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Libraries", html);
    }

    [Fact]
    public async Task SignIn_WithWrongPassword_StaysAnonymous()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);

        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, "Wrong-Password-99!");
        var response = await client.GetAsync("/admin/libraries");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task Logout_EndsTheSession()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);

        using var client = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);
        await client.GetAsync("/account/logout");
        var response = await client.GetAsync("/admin/libraries");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task PasswordRecovery_ChangesThePassword()
    {
        await using var factory = new ReelhouseWebFactory(_dataFolder);
        await AuthTestHelpers.CreateAdminAsync(factory);
        const string newPassword = "New-Password-2026!";

        using (var scope = factory.Services.CreateScope())
        {
            var recovery = scope.ServiceProvider.GetRequiredService<IAdministratorRecovery>();
            var result = await recovery.ResetAdministratorPasswordAsync(AuthTestHelpers.AdminUser, newPassword, CancellationToken.None);
            Assert.True(result.Succeeded);
        }

        using var oldClient = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, AuthTestHelpers.AdminPassword);
        Assert.Equal(HttpStatusCode.Redirect, (await oldClient.GetAsync("/admin/libraries")).StatusCode);

        using var newClient = await AuthTestHelpers.SignInAsync(factory, AuthTestHelpers.AdminUser, newPassword);
        Assert.Equal(HttpStatusCode.OK, (await newClient.GetAsync("/admin/libraries")).StatusCode);
    }
}
