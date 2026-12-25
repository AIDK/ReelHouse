using System.Net;
using Microsoft.Extensions.Options;

namespace Reelhouse.Application.Configuration;

/// <summary>
/// Rejects unsafe or ambiguous server options before the host starts listening.
/// </summary>
public sealed class ReelhouseOptionsValidator : IValidateOptions<ReelhouseOptions>
{
    /// <summary>Ports commonly used by other local software. Reelhouse must not claim them by default.</summary>
    public static readonly IReadOnlySet<int> ReservedPorts = new HashSet<int> { 80, 443, 5000, 5001, 8080 };

    public const int MinimumPort = 1024;

    public ValidateOptionsResult Validate(string? name, ReelhouseOptions options)
    {
        var failures = new List<string>();

        if (!IPAddress.TryParse(options.BindAddress, out _))
        {
            failures.Add($"{ReelhouseOptions.SectionName}:BindAddress must be an IP address.");
        }

        if (options.Port < MinimumPort || options.Port > 65535)
        {
            failures.Add($"{ReelhouseOptions.SectionName}:Port must be between {MinimumPort} and 65535.");
        }
        else if (ReservedPorts.Contains(options.Port))
        {
            failures.Add($"{ReelhouseOptions.SectionName}:Port {options.Port} is a common port used by other software. Choose another port.");
        }

        if (!string.IsNullOrWhiteSpace(options.DataFolder) && !Path.IsPathFullyQualified(options.DataFolder))
        {
            failures.Add($"{ReelhouseOptions.SectionName}:DataFolder must be an absolute path.");
        }

        if (options.ScanIntervalHours is < 0 or > 168)
        {
            failures.Add($"{ReelhouseOptions.SectionName}:ScanIntervalHours must be between 0 (off) and 168.");
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
