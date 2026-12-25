using System.Net;
using System.Net.Sockets;

namespace Reelhouse.Application.Network;

/// <summary>
/// Pure rules for home-network access: which clients and which Host names Reelhouse answers when it listens
/// beyond this PC. Public addresses and public names are always refused, so a port forward by mistake does not
/// expose it and a web page cannot reach it through a DNS trick.
/// </summary>
public static class LanAccessRules
{
    /// <summary>True for loopback, 10.x, 172.16-31.x, 192.168.x, 169.254.x (link local), IPv6 loopback, fc00::/7 and fe80::/10.</summary>
    public static bool IsPrivateOrLoopback(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 10
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            return (b[0] & 0xFE) == 0xFC || (b[0] == 0xFE && (b[1] & 0xC0) == 0x80);
        }

        return false;
    }

    /// <summary>
    /// True for localhost, a private or loopback IP address, a name ending in .local, or a single-word name
    /// (a Windows machine name). A port may follow. Anything else, such as a public domain name, is refused.
    /// </summary>
    public static bool IsAllowedHost(string? hostHeader)
    {
        if (string.IsNullOrWhiteSpace(hostHeader))
        {
            return false;
        }

        var host = hostHeader.Trim();
        if (host.StartsWith('['))
        {
            var end = host.IndexOf(']', StringComparison.Ordinal);
            if (end < 0)
            {
                return false;
            }

            return IPAddress.TryParse(host[1..end], out var v6) && IsPrivateOrLoopback(v6);
        }

        var colon = host.LastIndexOf(':');
        if (colon >= 0)
        {
            if (host.IndexOf(':', StringComparison.Ordinal) != colon)
            {
                return false;
            }

            host = host[..colon];
        }

        host = host.TrimEnd('.');
        if (host.Length == 0)
        {
            return false;
        }

        if (IPAddress.TryParse(host, out var ip))
        {
            return IsPrivateOrLoopback(ip);
        }

        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return host.IndexOf('.', StringComparison.Ordinal) < 0 && host.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');
    }
}
