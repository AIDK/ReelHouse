using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Reelhouse.Application.Network;

namespace Reelhouse.Infrastructure.Network;

/// <summary>What the running server is doing: listening on this PC only, or on the home network.</summary>
/// <param name="ListeningOnHomeNetwork">True when the server was started listening beyond loopback.</param>
/// <param name="Port">The TCP port.</param>
public sealed record HomeNetworkState(bool ListeningOnHomeNetwork, int Port)
{
    /// <summary>This PC's private IPv4 addresses on connected adapters, as tablet links need them. Never a public address.</summary>
    public static IReadOnlyList<string> PrivateAddresses()
    {
        var found = new List<string>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                {
                    var address = unicast.Address;
                    if (address.AddressFamily == AddressFamily.InterNetwork
                        && !IPAddress.IsLoopback(address)
                        && LanAccessRules.IsPrivateOrLoopback(address)
                        && !address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                    {
                        found.Add(address.ToString());
                    }
                }
            }
        }
        catch (NetworkInformationException)
        {
            // No adapter information: the page then shows no suggested links.
        }

        return found;
    }
}
