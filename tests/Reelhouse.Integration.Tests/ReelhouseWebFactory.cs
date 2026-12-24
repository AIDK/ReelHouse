using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace Reelhouse.Integration.Tests;

/// <summary>
/// Starts Reelhouse against a temporary data folder. Never touches the user's real data or media.
/// </summary>
public sealed class ReelhouseWebFactory(string dataFolder, IDictionary<string, string?>? extraSettings = null)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Reelhouse:DataFolder", dataFolder);

        if (extraSettings is not null)
        {
            foreach (var (key, value) in extraSettings)
            {
                builder.UseSetting(key, value);
            }
        }
    }
}
