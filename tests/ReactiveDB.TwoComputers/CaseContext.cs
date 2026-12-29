// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.TwoComputers;

/// <summary>Provides the resources and authenticated coordination channel for a case.</summary>
/// <param name="settings">Participant command options.</param>
/// <param name="workDirectory">This participant's run directory.</param>
/// <param name="local">Local TLS identity.</param>
/// <param name="peer">Trusted public certificates.</param>
/// <param name="control">Authenticated case channel.</param>
/// <param name="processes">Child processes owned by this case.</param>
internal sealed class CaseContext(
    Settings settings,
    string workDirectory,
    Certificates local,
    Certificates peer,
    ControlChannel control,
    CaseProcesses processes)
{
    /// <summary>Distance from the first port to the port on which factory A listens on the checker.</summary>
    internal const int SitePortOffset = 2;

    /// <summary>Gets the host listening address.</summary>
    internal IPAddress BindAddress { get; } = settings.BindAddress;

    /// <summary>Gets the TCP destination for the checker.</summary>
    internal string HostName { get; } = settings.HostName;

    /// <summary>Gets the data port reserved for the current case.</summary>
    internal int Port { get; } = settings.Port + 1;

    /// <summary>Gets the port of factory A on the checker, which follows the case data port.</summary>
    internal int SitePort => Port + SitePortOffset - 1;

    /// <summary>Gets this participant's run directory.</summary>
    internal string WorkDirectory { get; } = workDirectory;

    /// <summary>Gets the local server certificate and key.</summary>
    internal X509Certificate2 ServerCertificate => local.Server;

    /// <summary>Gets the local client certificate and key.</summary>
    internal X509Certificate2 ClientCertificate => local.Client;

    /// <summary>Gets the peer's public server certificate.</summary>
    internal X509Certificate2 PeerServerCertificate => peer.Server;

    /// <summary>Gets the peer's public client certificate.</summary>
    internal X509Certificate2 PeerClientCertificate => peer.Client;

    /// <summary>Gets the DNS name in the local server certificate.</summary>
    internal string LocalDnsName => local.DnsName;

    /// <summary>Gets the DNS name in the peer server certificate.</summary>
    internal string PeerDnsName => peer.DnsName;

    /// <summary>Gets the complete SHA-256 client certificate fingerprint.</summary>
    internal string PeerClientFingerprint => peer.Client.GetCertHashString(HashAlgorithmName.SHA256);

    /// <summary>Gets the authenticated case coordination channel.</summary>
    internal ControlChannel Control { get; } = control;

    /// <summary>Gets the child process owner for this case.</summary>
    internal CaseProcesses Processes { get; } = processes;

    /// <summary>Gets the revocation policy for isolated identities with no revocation service.</summary>
    internal X509RevocationMode RevocationMode => local.RevocationMode;

    /// <summary>Gets the numeric measurements to include in the report.</summary>
    internal Dictionary<string, double> Measurements { get; } = [];
}
