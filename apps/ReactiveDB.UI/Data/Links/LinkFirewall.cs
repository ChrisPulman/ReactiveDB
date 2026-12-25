// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>Explains how to let other computers through the firewall. The application never changes a firewall itself.</summary>
internal static class LinkFirewall
{
    /// <summary>Describes what to do on this operating system.</summary>
    /// <param name="port">TCP port.</param>
    /// <returns>One or two sentences.</returns>
    internal static string Hint(int port)
    {
        if (OperatingSystem.IsWindows())
        {
            return $"If others cannot connect, allow ReactiveDB in Windows Security under Firewall & network protection, or open TCP port {port}.";
        }

        return OperatingSystem.IsMacOS()
            ? "If others cannot connect, allow incoming connections for ReactiveDB in System Settings under Network, Firewall."
            : $"If others cannot connect, open TCP port {port} in the firewall, for example with: sudo ufw allow {port}/tcp";
    }
}
