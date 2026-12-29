// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Reflection;
using System.Runtime.InteropServices;

namespace ReactiveDB.TwoComputers;

/// <summary>Endpoint environment as seen on one participant.</summary>
/// <param name="Machine">Machine name from the operating system.</param>
/// <param name="OperatingSystem">Operating system description.</param>
/// <param name="Runtime">Running .NET version.</param>
/// <param name="GitRevision">Revision of the participant's build.</param>
/// <param name="LocalAddress">Local control connection endpoint.</param>
/// <param name="RemoteAddress">Remote control connection endpoint.</param>
internal sealed record Participant(string Machine, string OperatingSystem, string Runtime, string GitRevision, string LocalAddress, string RemoteAddress)
{
    /// <summary>Captures local build, runtime and connection metadata.</summary>
    /// <param name="channel">Authenticated control channel.</param>
    /// <returns>Local participant metadata.</returns>
    internal static Participant Capture(ControlChannel channel)
    {
        var version = typeof(Participant).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var separator = version?.LastIndexOf('+') ?? -1;
        var revision = separator >= 0 ? version![(separator + 1)..] : "unavailable";
        return new(Environment.MachineName, RuntimeInformation.OSDescription, RuntimeInformation.FrameworkDescription, revision, channel.LocalAddress, channel.RemoteAddress);
    }
}
