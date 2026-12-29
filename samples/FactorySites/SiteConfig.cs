// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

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

    /// <summary>Host name field.</summary>
    private const string HostKey = "host";

    /// <summary>Neighbour list field.</summary>
    private const string PeersKey = "peers";

    /// <summary>Explicit choice of the factories that central serves.</summary>
    private const string FactoriesKey = "factories";

    /// <summary>Imported server certificate field.</summary>
    private const string ServerCertificateKey = "serverCertificate";

    /// <summary>Imported client certificate field.</summary>
    private const string ClientCertificateKey = "clientCertificate";

    /// <summary>Default central listener port.</summary>
    private const int CentralPort = 7440;

    /// <summary>Default factory A listener port.</summary>
    private const int FirstPort = 7441;

    /// <summary>Default factory B listener port.</summary>
    private const int SecondPort = 7442;

    /// <summary>Every factory, which central requires unless its configuration names fewer.</summary>
    private static readonly string[] AllFactories = ["a", "b"];

    /// <summary>Layout of a rewritten configuration.</summary>
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true };

    /// <summary>Gets the message for a central site that runs with fewer factories, or null for a complete topology.</summary>
    internal string? Notice => Role == Central && Peers.Length < AllFactories.Length
        ? $"The factories field of {FileName} names only {Peers[0].Role}. Central runs without the other factory and gives it no access."
        : null;

    /// <summary>Names the environment variable with the password of a site.</summary>
    /// <param name="role">Site name.</param>
    /// <returns>The variable name.</returns>
    internal static string PasswordVariable(string role) => $"FACTORY_{role.ToUpperInvariant()}_PASSWORD";

    /// <summary>Checks a role name.</summary>
    /// <param name="role">Candidate name.</param>
    /// <returns>Whether the name is central or a factory.</returns>
    internal static bool IsRole(string? role) => role is Central or "a" or "b";

    /// <summary>Selects the listener port of a role when the operator names none.</summary>
    /// <param name="role">Site name.</param>
    /// <returns>The documented port.</returns>
    internal static int DefaultPort(string role) => role switch
    {
        Central => CentralPort,
        "a" => FirstPort,
        _ => SecondPort,
    };

    /// <summary>Creates a separate config and key bundle for each role.</summary>
    /// <param name="directory">New output directory.</param>
    /// <param name="central">Central server DNS name.</param>
    /// <param name="a">Factory A DNS name.</param>
    /// <param name="b">Factory B DNS name.</param>
    internal static void Setup(string directory, string central, string a, string b)
    {
        var hashes = Provision.Create(directory, central, a, b);
        var office = new Peer(Central, central, CentralPort, hashes[Central]);
        var first = new Peer("a", a, FirstPort, hashes["a"]);
        var second = new Peer("b", b, SecondPort, hashes["b"]);
        Write(Path.Combine(directory, office.Role), office, [first, second]);
        Write(Path.Combine(directory, first.Role), first, [office]);
        Write(Path.Combine(directory, second.Role), second, [office]);
    }

    /// <summary>Adds or replaces an imported peer and keeps every other setting of the site.</summary>
    /// <param name="directory">Local site directory.</param>
    /// <param name="peer">Verified peer with its certificates.</param>
    /// <exception cref="InvalidDataException">The site cannot have this peer.</exception>
    internal static void Import(string directory, Peer peer)
    {
        if (File.Exists(Path.Combine(directory, Provision.RootFile)))
        {
            throw new InvalidDataException("This directory came from setup and trusts a shared root. Enroll the site in a new directory.");
        }

        var path = Path.Combine(directory, FileName);
        var root = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        var peers = root[PeersKey]!.AsArray();
        for (var index = peers.Count - 1; index >= 0; index--)
        {
            if ((string?)peers[index]![RoleKey] == peer.Role)
            {
                peers.RemoveAt(index);
            }
        }

        // Use the JsonNode overload because the peer is already a JSON object.
        JsonNode imported = new JsonObject
        {
            [RoleKey] = peer.Role,
            [HostKey] = peer.Host,
            [PortKey] = peer.Port,
            [ClientHash] = peer.Fingerprint,
            [ServerCertificateKey] = peer.ServerCertificate,
            [ClientCertificateKey] = peer.ClientCertificate,
        };
        peers.Add(imported);

        // Validate the result before it replaces the working file.
        var content = root.ToJsonString(_indented);
        using var json = JsonDocument.Parse(content);
        _ = Parse(json.RootElement, false);
        var temporary = $"{path}.new";
        File.WriteAllText(temporary, content);
        File.Move(temporary, path, true);
    }

    /// <summary>Loads the closed set of peers and validates grants before listening.</summary>
    /// <param name="directory">Local bundle directory.</param>
    /// <returns>Validated site configuration.</returns>
    /// <exception cref="InvalidDataException">The topology or grant is invalid.</exception>
    internal static SiteConfig Read(string directory)
    {
        using var file = File.OpenRead(Path.Combine(directory, FileName));
        using var json = JsonDocument.Parse(file);
        return Parse(json.RootElement, true);
    }

    /// <summary>Writes a loopback-bound starting configuration without secrets.</summary>
    /// <param name="directory">Site directory.</param>
    /// <param name="local">Local site.</param>
    /// <param name="peers">Allowed peers.</param>
    internal static void Write(string directory, Peer local, Peer[] peers)
    {
        using var file = File.Open(Path.Combine(directory, FileName), FileMode.CreateNew);
        using var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteString(RoleKey, local.Role);
        writer.WriteString("bind", IPAddress.Loopback.ToString());
        writer.WriteNumber(PortKey, local.Port);
        writer.WriteStartArray(PeersKey);
        foreach (var peer in peers)
        {
            writer.WriteStartObject();
            writer.WriteString(RoleKey, peer.Role);
            writer.WriteString(HostKey, peer.Host);
            writer.WriteNumber(PortKey, peer.Port);
            writer.WriteString(ClientHash, peer.Fingerprint);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>Validates a complete or partly enrolled configuration.</summary>
    /// <param name="root">Configuration object.</param>
    /// <param name="complete">Whether every expected peer must be present.</param>
    /// <returns>Validated site configuration.</returns>
    /// <exception cref="InvalidDataException">The topology or grant is invalid.</exception>
    private static SiteConfig Parse(JsonElement root, bool complete)
    {
        var role = root.GetProperty(RoleKey).GetString();
        if (role is null || !IsRole(role))
        {
            throw new InvalidDataException("Expected role central, a or b.");
        }

        var bind = IPAddress.Parse(root.GetProperty("bind").GetString()!);
        return new(role, new IPEndPoint(bind, Port(root)), ReadPeers(role, root, complete));
    }

    /// <summary>Validates the neighbour list.</summary>
    /// <param name="role">Local role.</param>
    /// <param name="root">Configuration object.</param>
    /// <param name="complete">Whether every expected peer must be present.</param>
    /// <returns>Expected neighbours.</returns>
    /// <exception cref="InvalidDataException">Invalid peer or grant.</exception>
    private static Peer[] ReadPeers(string role, JsonElement root, bool complete)
    {
        var remaining = new HashSet<string>(ExpectedPeers(role, root));
        var grants = new HashSet<string>(StringComparer.Ordinal);
        var peers = new List<Peer>();
        foreach (var peer in root.GetProperty(PeersKey).EnumerateArray())
        {
            var remote = peer.GetProperty(RoleKey).GetString();
            var host = peer.GetProperty(HostKey).GetString();
            var hash = peer.GetProperty(ClientHash).GetString()?.ToUpperInvariant() ?? string.Empty;
            if (remote is null || !remaining.Remove(remote) || string.IsNullOrWhiteSpace(host)
                || !ValidHash(hash) || !grants.Add(hash))
            {
                throw new InvalidDataException($"Invalid or unexpected peer {remote}: check its role, hostname and unique client fingerprint.");
            }

            var (server, client) = ReadCertificates(peer, hash);
            peers.Add(new(remote, host, Port(peer), hash, server, client));
        }

        CheckTopology(role, peers, complete ? remaining : []);
        return [.. peers];
    }

    /// <summary>Requires one kind of trust for all peers and reports the peers that are still missing.</summary>
    /// <param name="role">Local role.</param>
    /// <param name="peers">Configured peers.</param>
    /// <param name="missing">Expected peers without an entry.</param>
    /// <exception cref="InvalidDataException">The peers are mixed or incomplete.</exception>
    private static void CheckTopology(string role, List<Peer> peers, HashSet<string> missing)
    {
        if (peers.Exists(peer => (peer.ServerCertificate is null) != (peers[0].ServerCertificate is null)))
        {
            throw new InvalidDataException("Import every peer, or let every peer use the shared root. The two cannot be mixed.");
        }

        if (missing.Count == 0)
        {
            return;
        }

        var hint = role == Central
            ? $" To run central with one factory on purpose, name it in {FileName}, for example \"{FactoriesKey}\": [\"a\"]."
            : string.Empty;
        throw new InvalidDataException($"Missing site peer {string.Join(" and ", missing)}. Import its public file.{hint}");
    }

    /// <summary>Reads the imported certificates of a peer and compares the client certificate with its grant.</summary>
    /// <param name="peer">Peer configuration.</param>
    /// <param name="hash">Client fingerprint that receives the grant.</param>
    /// <returns>Both certificates as Base64 DER, or nulls for a peer under the shared root.</returns>
    /// <exception cref="InvalidDataException">One certificate is missing or the grant names another certificate.</exception>
    private static (string? Server, string? Client) ReadCertificates(JsonElement peer, string hash)
    {
        var server = peer.TryGetProperty(ServerCertificateKey, out var first) ? first.GetString() : null;
        var client = peer.TryGetProperty(ClientCertificateKey, out var second) ? second.GetString() : null;
        if (server is null && client is null)
        {
            return (null, null);
        }

        return server is null || client is null
            || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Convert.FromBase64String(client)), Convert.FromHexString(hash))
            ? throw new InvalidDataException("An imported peer needs both certificates and the fingerprint of its client certificate.")
            : (server, client);
    }

    /// <summary>Selects the expected neighbours for a site.</summary>
    /// <param name="role">Local site role.</param>
    /// <param name="root">Configuration object.</param>
    /// <returns>Required remote roles.</returns>
    /// <exception cref="InvalidDataException">The explicit choice of factories is invalid.</exception>
    private static string[] ExpectedPeers(string role, JsonElement root)
    {
        if (!root.TryGetProperty(FactoriesKey, out var choice))
        {
            return role == Central ? AllFactories : [Central];
        }

        var chosen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in choice.EnumerateArray())
        {
            if (role != Central || item.GetString() is not ("a" or "b") || !chosen.Add(item.GetString()!))
            {
                throw new InvalidDataException($"Only central can set {FactoriesKey}, and it names a, b or both once.");
            }
        }

        return chosen.Count == 0 ? throw new InvalidDataException($"The {FactoriesKey} field must name at least one factory.") : [.. chosen];
    }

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
}
