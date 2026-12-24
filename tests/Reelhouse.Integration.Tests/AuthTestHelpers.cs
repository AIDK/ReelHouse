using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Reelhouse.Application.Security;
using Xunit;

namespace Reelhouse.Integration.Tests;

internal static class AuthTestHelpers
{
    public const string AdminUser = "admin";

    // Meets the Identity rules: 12+ characters with upper, lower, digit and symbol.
    public const string AdminPassword = "Correct-Horse-42!";

    public static async Task CreateAdminAsync(WebApplicationFactory<Program> factory, string user = AdminUser, string password = AdminPassword)
    {
        using var scope = factory.Services.CreateScope();
        var setup = scope.ServiceProvider.GetRequiredService<IAdministratorSetup>();
        var result = await setup.CreateFirstAdministratorAsync(user, password, CancellationToken.None);
        Assert.Equal(AdministratorSetupStatus.Created, result.Status);
    }

    /// <summary>Posts the login form once and returns the raw response, so cookie headers can be checked.</summary>
    public static async Task<(HttpClient Client, HttpResponseMessage Response)> PostLoginAsync(
        WebApplicationFactory<Program> factory, string user, string password, bool rememberMe)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var form = ReadHiddenFields(await client.GetStringAsync("/login"));
        form["Input.UserName"] = user;
        form["Input.Password"] = password;
        if (rememberMe)
        {
            form["Input.RememberMe"] = "true";
        }

        return (client, await client.PostAsync("/login", new FormUrlEncodedContent(form)));
    }

    /// <summary>Posts the login form the way a browser does, keeping the cookie jar.</summary>
    public static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> factory, string user, string password)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var page = await client.GetStringAsync("/login");
        var form = ReadHiddenFields(page);
        form["Input.UserName"] = user;
        form["Input.Password"] = password;

        await client.PostAsync("/login", new FormUrlEncodedContent(form));
        return client;
    }

    internal static Dictionary<string, string> ReadHiddenFields(string html)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (Match input in Regex.Matches(html, "<input[^>]*>", RegexOptions.IgnoreCase))
        {
            var tag = input.Value;
            if (!tag.Contains("type=\"hidden\"", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = Regex.Match(tag, "name=\"([^\"]+)\"").Groups[1].Value;
            var value = Regex.Match(tag, "value=\"([^\"]*)\"").Groups[1].Value;
            if (name.Length > 0)
            {
                fields[name] = WebUtility.HtmlDecode(value);
            }
        }

        return fields;
    }
}
