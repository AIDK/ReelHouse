namespace Reelhouse.Application.Configuration;

/// <summary>
/// Server options bound from the <c>Reelhouse</c> configuration section.
/// Validated at startup by <see cref="ReelhouseOptionsValidator"/>.
/// </summary>
public sealed class ReelhouseOptions
{
    public const string SectionName = "Reelhouse";

    /// <summary>IP address Kestrel listens on. Loopback by default.</summary>
    public string BindAddress { get; set; } = "127.0.0.1";

    /// <summary>TCP port. Dedicated default that avoids common development ports.</summary>
    public int Port { get; set; } = 7420;

    /// <summary>
    /// Folder for the database and other application data. Must never be a media root.
    /// Empty means <c>%LOCALAPPDATA%\Reelhouse</c>.
    /// </summary>
    public string? DataFolder { get; set; }

    /// <summary>
    /// Sends a Content-Security-Policy header that only lets pages load scripts, styles, pictures and video from
    /// Reelhouse itself. Turn it off only if a browser extension or odd browser breaks the pages.
    /// </summary>
    public bool SendContentSecurityPolicy { get; set; } = true;

    /// <summary>Hours between automatic rescans of every library. 0 turns them off. Default 12.</summary>
    public int ScanIntervalHours { get; set; } = 12;

    /// <summary>Returns the effective data folder.</summary>
    public string ResolveDataFolder() =>
        string.IsNullOrWhiteSpace(DataFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Reelhouse")
            : DataFolder;
}
