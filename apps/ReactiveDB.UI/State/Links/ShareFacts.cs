// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.State.Links;

/// <summary>Everything that the Share section shows, read at one moment on a worker thread.</summary>
/// <param name="Definition">What is shared, with whom and where.</param>
/// <param name="IsRunning">Whether clients can connect now.</param>
/// <param name="IsStored">Whether the definition is kept after closing.</param>
/// <param name="Connected">Connected clients.</param>
/// <param name="Hosts">Addresses of this computer that apply.</param>
/// <param name="Authority">Certificate of the authority, or null.</param>
/// <param name="Server">Certificate of this computer, or null.</param>
/// <param name="Problem">Why the settings of an earlier time are gone, or null.</param>
internal sealed record ShareFacts(
    SharedDefinition Definition,
    bool IsRunning,
    bool IsStored,
    IReadOnlyList<SharedClient> Connected,
    IReadOnlyList<string> Hosts,
    CertificateFacts? Authority,
    CertificateFacts? Server,
    string? Problem)
{
    /// <summary>Reads the facts.</summary>
    /// <param name="database">Shared database.</param>
    /// <param name="certificates">Certificates of this computer.</param>
    /// <returns>The facts.</returns>
    internal static ShareFacts Read(SharedDatabase database, LinkCertificates certificates)
    {
        var definition = database.Definition.Value;
        return new(
            definition,
            database.IsRunning,
            database.IsStored,
            database.Connected,
            LinkAddresses.Hosts(definition.OnlyThisComputer),
            CertificateFacts.Of(certificates.Authority()),
            CertificateFacts.Of(certificates.Server()),
            database.Problem);
    }

    /// <summary>Names the connected clients.</summary>
    /// <param name="connected">At least one client.</param>
    /// <returns>Text such as "2 clients connected: Ada, Bob".</returns>
    internal static string Describe(IReadOnlyList<SharedClient> connected)
    {
        var names = new string[connected.Count];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = connected[index].Name;
        }

        return $"{StatusText.Count(names.Length, "client")} connected: {string.Join(", ", names)}";
    }

    /// <summary>Tells whether a client can connect.</summary>
    /// <param name="client">Client.</param>
    /// <param name="now">Present time.</param>
    /// <returns>Short text.</returns>
    internal string State(SharedClient client, DateTimeOffset now) => client switch
    {
        { IsRevoked: true } => "Withdrawn",
        _ when IsConnected(client.Fingerprint) => "Connected",
        { Authority: { } authority } when authority != Authority?.Fingerprint => "Invite again",
        _ => CertificateFacts.Validity(client.Expires, now),
    };

    /// <summary>Reports whether a client is connected now.</summary>
    /// <param name="fingerprint">Fingerprint of its certificate, because two clients can have the same name.</param>
    /// <returns>Whether it is connected.</returns>
    private bool IsConnected(string fingerprint)
    {
        foreach (var client in Connected)
        {
            if (client.Fingerprint == fingerprint)
            {
                return true;
            }
        }

        return false;
    }
}
