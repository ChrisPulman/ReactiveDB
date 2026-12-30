// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Finds the addresses of this computer and free ports.</summary>
internal static class LinkAddresses
{
    /// <summary>Port that is suggested first.</summary>
    internal const int DefaultPort = 5480;

    /// <summary>Name under which a computer reaches itself.</summary>
    internal const string Localhost = "localhost";

    /// <summary>Ports that are tried after the first one.</summary>
    private const int PortsToTry = 50;

    /// <summary>Gets the address on which only programs of this computer can connect.</summary>
    internal static IPAddress OnlyThisComputer => IPAddress.Loopback;

    /// <summary>Gets the address on which every network of this computer can connect.</summary>
    internal static IPAddress EveryNetwork => Socket.OSSupportsIPv6 ? IPAddress.IPv6Any : IPAddress.Any;

    /// <summary>Finds a port that no program uses.</summary>
    /// <param name="preferred">First choice.</param>
    /// <returns>The first free port from there on, or any free port.</returns>
    internal static int FreePort(int preferred = DefaultPort)
    {
        for (var port = preferred; port < Math.Min(preferred + PortsToTry, IPEndPoint.MaxPort); port++)
        {
            if (TryPort(port) is { } free)
            {
                return free;
            }
        }

        return TryPort(0) ?? preferred;
    }

    /// <summary>Lists the names and addresses under which other computers reach this one.</summary>
    /// <param name="onlyThisComputer">Whether only programs of this computer can connect.</param>
    /// <returns>Network addresses first, because every network understands them, then the computer name.</returns>
    internal static List<string> Hosts(bool onlyThisComputer)
    {
        if (onlyThisComputer)
        {
            return [Localhost, IPAddress.Loopback.ToString()];
        }

        var hosts = new List<string>();
        foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (network.OperationalStatus is OperationalStatus.Up && network.NetworkInterfaceType is not NetworkInterfaceType.Loopback)
            {
                Add(hosts, network.GetIPProperties().UnicastAddresses);
            }
        }

        hosts.Add(Dns.GetHostName());
        return hosts;
    }

    /// <summary>Adds the addresses of one network that other computers can use.</summary>
    /// <param name="hosts">Receives the addresses.</param>
    /// <param name="addresses">Addresses of the network.</param>
    private static void Add(List<string> hosts, UnicastIPAddressInformationCollection addresses)
    {
        foreach (var information in addresses)
        {
            var address = information.Address;
            if (address.AddressFamily is AddressFamily.InterNetwork && !hosts.Contains(address.ToString()))
            {
                hosts.Add(address.ToString());
            }
        }
    }

    /// <summary>Binds a port for a moment without accepting connections.</summary>
    /// <param name="port">Port, or 0 for any free one.</param>
    /// <returns>The free port, or null when it is used.</returns>
    private static int? TryPort(int port)
    {
        if (port != 0 && (IsUsed(port) || IsBound(IPAddress.Loopback, port) || (Socket.OSSupportsIPv6 && IsBound(IPAddress.IPv6Loopback, port))))
        {
            return null;
        }

        // Both kinds of addresses, because a program that uses only one of them takes the port as well.
        using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                // Otherwise Windows allows the port here although a program uses it on one address.
                socket.ExclusiveAddressUse = true;
            }

            // Binding checks availability without listening, which can trigger a Windows firewall prompt.
            socket.Bind(new IPEndPoint(socket.AddressFamily is AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, port));
            return ((IPEndPoint)socket.LocalEndPoint!).Port;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    /// <summary>Reports whether a program holds a port on one address. macOS allows the port on all addresses although a program holds it on one.</summary>
    /// <param name="address">Address of this computer.</param>
    /// <param name="port">Port.</param>
    /// <returns>Whether the port is used there. An address that this computer does not have is not used.</returns>
    private static bool IsBound(IPAddress address, int port)
    {
        using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.ExclusiveAddressUse = true;
            socket.Bind(new IPEndPoint(address, port));
            return false;
        }
        catch (SocketException error)
        {
            return error.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied;
        }
    }

    /// <summary>Reports whether a program listens at a port. macOS allows it a second time when that program uses one address only.</summary>
    /// <param name="port">Port.</param>
    /// <returns>Whether the port is used. A system that does not list the programs reports it as free.</returns>
    private static bool IsUsed(int port)
    {
        try
        {
            return Array.Exists(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners(), used => used.Port == port);
        }
        catch (Exception error) when (error is NetworkInformationException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
