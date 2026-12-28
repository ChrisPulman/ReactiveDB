// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Text.Json;

namespace FactorySites;

/// <summary>One application instance and its permitted neighbours.</summary>
/// <param name="Role">Local role.</param>
/// <param name="Listen">Local endpoint.</param>
/// <param name="Peers">Outbound destinations and matching grants.</param>
internal sealed record SiteConfig(string Role, IPEndPoint Listen, Peer[] Peers)
{
    /// <summary>Central role name.</summary>
    internal const string Central = "central";

    /// <summary>Local file name.</summary>
    private const string FileName = "site.json";

    /// <summary>Client certificate fingerprint field.</summary>
    private const string ClientHash = "clientSha256";

    /// <summary>Remote role name field.</summary>
    private const string RoleKey = "role";

    /// <summary>TCP port field.</summary>
    private const string PortKey = "port";

    /// <summary>Creates a separate config and key bundle for each role.</summary>
    /// <param name="directory">New output directory.</param>
    /// <param name="central">Central server DNS name.</param>
    /// <param name="a">Factory A DNS name.</param>
    /// <param name="b">Factory B DNS name.</param>
    internal static void Setup(string directory, string central, string a, string b)
    {
        const int centralPort = 7440;
        const int firstPort = 7441;
        const int secondPort = 7442;
        var hashes = Provision.Create(directory, central, a, b);
        var office = new Peer(Central, central, centralPort, hashes[Central]);
        var first = new Peer("a", a, firstPort, hashes["a"]);
        var second = new Peer("b", b, secondPort, hashes["b"]);
        Write(directory, office, [first, second]);
        Write(directory, first, [office]);
        Write(directory, second, [office]);
    }

    /// <summary>Loads the closed set of peers and validates grants before listening.</summary>
    /// <param name="directory">Local bundle directory.</param>
    /// <returns>Validated site configuration.</returns>
    /// <exception cref="InvalidDataException">The topology or grant is invalid.</exception>
    internal static SiteConfig Read(string directory)
    {
        using var file = File.OpenRead(Path.Combine(directory, FileName));
        using var json = JsonDocument.Parse(file);
        var root = json.RootElement;
        var role = root.GetProperty(RoleKey).GetString();
        if (role is not (Central or "a" or "b"))
        {
            throw new InvalidDataException("Expected role central, a or b.");
        }

        var bind = IPAddress.Parse(root.GetProperty("bind").GetString()!);
        return new(role, new IPEndPoint(bind, Port(root)), ReadPeers(role, root));
    }

    /// <summary>Validates the neighbour list.</summary>
    /// <param name="role">Local role.</param>
    /// <param name="root">Configuration object.</param>
    /// <returns>Expected neighbours.</returns>
    /// <exception cref="InvalidDataException">Invalid peer or grant.</exception>
    private static Peer[] ReadPeers(string role, JsonElement root)
    {
        var remaining = new HashSet<string>(ExpectedPeers(role));
        var grants = new HashSet<string>(StringComparer.Ordinal);
        var peers = new List<Peer>();
        foreach (var peer in root.GetProperty(nameof(peers)).EnumerateArray())
        {
            var remote = peer.GetProperty(RoleKey).GetString();
            var host = peer.GetProperty("host").GetString();
            var hash = peer.GetProperty(ClientHash).GetString()?.ToUpperInvariant() ?? string.Empty;
            if (remote is null || !remaining.Remove(remote) || string.IsNullOrWhiteSpace(host)
                || !ValidHash(hash) || !grants.Add(hash))
            {
                throw new InvalidDataException("Invalid peer role, hostname or unique client fingerprint.");
            }

            peers.Add(new(remote, host, Port(peer), hash));
        }

        if (remaining.Count != 0)
        {
            throw new InvalidDataException("Missing site peer.");
        }

        return [.. peers];
    }

    /// <summary>Selects the expected neighbours for a site.</summary>
    /// <param name="role">Local site role.</param>
    /// <returns>Required remote roles.</returns>
    private static string[] ExpectedPeers(string role) => role == Central ? ["a", "b"] : [Central];

    /// <summary>Checks the full SHA-256 certificate fingerprint.</summary>
    /// <param name="hash">Configured hexadecimal string.</param>
    /// <returns>Whether the string represents 32 bytes.</returns>
    private static bool ValidHash(string hash)
    {
        const int sha256Length = 64;
        foreach (var digit in hash)
        {
            if (!char.IsAsciiHexDigit(digit))
            {
                return false;
            }
        }

        return hash.Length == sha256Length;
    }

    /// <summary>Reads a nonzero TCP port.</summary>
    /// <param name="item">Endpoint configuration.</param>
    /// <returns>Valid TCP port.</returns>
    /// <exception cref="InvalidDataException">The port is outside the TCP range.</exception>
    private static int Port(JsonElement item)
    {
        var port = item.GetProperty(PortKey).GetInt32();
        return port is > 0 and <= IPEndPoint.MaxPort ? port : throw new InvalidDataException("Invalid TCP port.");
    }

    /// <summary>Writes a loopback-bound starting configuration without secrets.</summary>
    /// <param name="directory">Bundle root.</param>
    /// <param name="local">Local site.</param>
    /// <param name="peers">Allowed peers.</param>
    private static void Write(string directory, Peer local, Peer[] peers)
    {
        using var file = File.Open(Path.Combine(directory, local.Role, FileName), FileMode.CreateNew);
        using var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteString(RoleKey, local.Role);
        writer.WriteString("bind", IPAddress.Loopback.ToString());
        writer.WriteNumber(PortKey, local.Port);
        writer.WriteStartArray("peers");
        foreach (var peer in peers)
        {
            writer.WriteStartObject();
            writer.WriteString(RoleKey, peer.Role);
            writer.WriteString("host", peer.Host);
            writer.WriteNumber(PortKey, peer.Port);
            writer.WriteString(ClientHash, peer.Fingerprint);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
