// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>Where a shared database can be reached.</summary>
/// <param name="Name">Name shown to the user.</param>
/// <param name="Hosts">Host names or network addresses, tried in this order.</param>
/// <param name="Port">TCP port.</param>
/// <param name="ServerName">Name in the certificate of the server, or an empty string when the certificate contains the used address.</param>
/// <param name="CheckRevocation">Whether an online service is asked if the certificate of the server was revoked. Private authorities have none.</param>
internal sealed record LinkTarget(string Name, IReadOnlyList<string> Hosts, int Port, string ServerName = "", bool CheckRevocation = false)
{
    /// <summary>Gets the first address with its port.</summary>
    internal string Location => $"{Hosts[0]}:{Port}";

    /// <summary>Writes one address with its port.</summary>
    /// <param name="host">Position of the address.</param>
    /// <returns>Address for a message.</returns>
    internal string Address(int host) => Hosts[host].Contains(':') ? $"[{Hosts[host]}]:{Port}" : $"{Hosts[host]}:{Port}";

    /// <summary>Lists every address with its port.</summary>
    /// <returns>Addresses for a message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Addresses()
    {
        var addresses = new List<string>(Hosts.Count);
        for (var host = 0; host < Hosts.Count; host++)
        {
            addresses.Add(Address(host));
        }

        return string.Join(" or ", addresses);
    }
}
