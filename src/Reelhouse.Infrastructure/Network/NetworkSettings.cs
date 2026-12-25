using System.Text.Json;

namespace Reelhouse.Infrastructure.Network;

/// <summary>
/// The home-network switch, kept in network.json in the data folder. It is read once at start-up, before the
/// server begins listening, so changing it takes effect after a restart. A missing or unreadable file means off.
/// </summary>
public static class NetworkSettings
{
    public const string FileName = "network.json";

    private sealed record Stored(bool HomeNetworkAccess);

    public static bool ReadHomeNetworkAccess(string dataFolder)
    {
        try
        {
            var path = Path.Combine(dataFolder, FileName);
            if (!File.Exists(path))
            {
                return false;
            }

            var info = new FileInfo(path);
            if (info.Length > 4096)
            {
                return false;
            }

            return JsonSerializer.Deserialize<Stored>(File.ReadAllText(path))?.HomeNetworkAccess ?? false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    public static void WriteHomeNetworkAccess(string dataFolder, bool enabled)
    {
        Directory.CreateDirectory(dataFolder);
        var path = Path.Combine(dataFolder, FileName);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new Stored(enabled)));
        File.Move(temp, path, overwrite: true);
    }
}
