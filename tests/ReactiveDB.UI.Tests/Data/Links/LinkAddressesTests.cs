// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks port suggestions without opening a network listener.</summary>
public sealed class LinkAddressesTests
{
    /// <summary>A bound socket reserves a port even before it listens, on either address family.</summary>
    /// <param name="ipv6">Whether to reserve the IPv6 loopback address.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SkipsBoundPorts(bool ipv6)
    {
        if (ipv6 && !Socket.OSSupportsIPv6)
        {
            return;
        }

        var address = ipv6 ? IPAddress.IPv6Loopback : IPAddress.Loopback;
        using var reserved = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        reserved.ExclusiveAddressUse = true;
        reserved.Bind(new IPEndPoint(address, 0));
        if (!OperatingSystem.IsWindows())
        {
            // Unix Bind enables SO_REUSEADDR, so disable it afterwards to reserve the port exclusively.
            reserved.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, false);
        }

        var port = ((IPEndPoint)reserved.LocalEndPoint!).Port;

        await Assert.That(LinkAddresses.FreePort(port)).IsNotEqualTo(port);
    }

    /// <summary>An ephemeral suggestion is released and can be reserved again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReleasesSuggestedPort()
    {
        var port = LinkAddresses.FreePort(0);
        await Assert.That(port).IsGreaterThan(0);
        await Assert.That(Array.Exists(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners(), endpoint => endpoint.Port == port)).IsFalse();

        using var reserved = new Socket(SocketType.Stream, ProtocolType.Tcp);
        reserved.ExclusiveAddressUse = true;
        reserved.Bind(new IPEndPoint(LinkAddresses.EveryNetwork, port));
        await Assert.That(((IPEndPoint)reserved.LocalEndPoint!).Port).IsEqualTo(port);
    }
}
