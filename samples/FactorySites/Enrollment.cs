// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FactorySites;

/// <summary>Creates the keys of a site on its own computer and exchanges only public files with the peers.</summary>
internal static partial class Enrollment
{
    /// <summary>Format name of the public file.</summary>
    private const string Format = "factory-sites-v1";

    /// <summary>Largest public file that is read.</summary>
    private const int MaximumFileSize = 64 * 1024;

    /// <summary>Creates a site directory with its private keys, a configuration without peers and the public file.</summary>
    /// <param name="directory">A new directory to create.</param>
    /// <param name="role">Site name.</param>
    /// <param name="host">DNS name that the peers dial.</param>
    /// <param name="port">Listener port, or null for the port of the role.</param>
    /// <returns>The path of the public file and its SHA-256 fingerprint.</returns>
    /// <exception cref="ArgumentException">The role, name or port is invalid.</exception>
    internal static (string Path, string Fingerprint) Create(string directory, string role, string host, string? port)
    {
        if (!SiteConfig.IsRole(role))
        {
            throw new ArgumentException("Expected role central, a or b.");
        }

        var listen = SiteConfig.DefaultPort(role);
        if (port is not null
            && (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out listen) || listen is < 1 or > IPEndPoint.MaxPort))
        {
            throw new ArgumentException("Invalid TCP port.");
        }

        var (server, client) = Provision.CreateSite(directory, role, host);
        SiteConfig.Write(directory, new(role, host, listen, string.Empty), []);
        var content = JsonSerializer.SerializeToUtf8Bytes(new(Format, role, host, listen, server, client), PublicSiteJson.Default.PublicSite);
        var path = Path.GetFullPath(Path.Combine(directory, $"{role}.public.json"));
        File.WriteAllBytes(path, content);
        return (path, Convert.ToHexString(SHA256.HashData(content)));
    }

    /// <summary>Verifies the public file of a peer and makes its certificates the only trust for this peer.</summary>
    /// <param name="directory">Local enrolled site directory.</param>
    /// <param name="file">Public file of the peer.</param>
    /// <param name="expected">SHA-256 fingerprint of the file, received over a trusted channel.</param>
    /// <returns>The imported peer.</returns>
    /// <exception cref="InvalidDataException">The file differs from the fingerprint or contains unsuitable data.</exception>
    internal static Peer Import(string directory, string file, string expected)
    {
        if (new FileInfo(file).Length > MaximumFileSize)
        {
            throw new InvalidDataException("The public file is too large.");
        }

        var content = File.ReadAllBytes(file);
        var actual = Convert.ToHexString(SHA256.HashData(content));
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"The public file has the SHA-256 fingerprint {actual}, not the expected one. Nothing was imported.");
        }

        var site = JsonSerializer.Deserialize(content, PublicSiteJson.Default.PublicSite);
        if (site is not { Format: Format, Role: { } role, Host: { } host, ServerCertificate: { } server, ClientCertificate: { } client }
            || site.Port is < 1 or > IPEndPoint.MaxPort || Uri.CheckHostName(host) != UriHostNameType.Dns)
        {
            throw new InvalidDataException("This is not a valid public file of a site.");
        }

        using var serverCertificate = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(server));
        using var clientCertificate = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(client));
        Verify(serverCertificate, Provision.ServerUsage, nameof(server));
        Verify(clientCertificate, Provision.ClientUsage, nameof(client));
        if (!serverCertificate.MatchesHostname(host, allowCommonName: false))
        {
            throw new InvalidDataException($"The server certificate is not valid for {host}.");
        }

        // Store the certificates as loaded, so that the grant and the trust describe the same bytes.
        var peer = new Peer(
            role,
            host,
            site.Port,
            clientCertificate.GetCertHashString(HashAlgorithmName.SHA256),
            Convert.ToBase64String(serverCertificate.RawData),
            Convert.ToBase64String(clientCertificate.RawData));
        SiteConfig.Import(directory, peer);
        return peer;
    }

    /// <summary>Requires a valid self-signed certificate for one purpose that cannot issue other certificates.</summary>
    /// <param name="certificate">Certificate of the peer.</param>
    /// <param name="usage">Required and only enhanced key usage.</param>
    /// <param name="name">Certificate name for the message.</param>
    /// <exception cref="InvalidDataException">The certificate is unsuitable.</exception>
    private static void Verify(X509Certificate2 certificate, string usage, string name)
    {
        var isLeaf = false;
        var hasUsage = false;
        foreach (var extension in certificate.Extensions)
        {
            if (extension is X509BasicConstraintsExtension constraints)
            {
                isLeaf = !constraints.CertificateAuthority;
            }
            else if (extension is X509EnhancedKeyUsageExtension purposes)
            {
                hasUsage = purposes.EnhancedKeyUsages.Count == 1 && purposes.EnhancedKeyUsages[0].Value == usage;
            }
        }

        if (!isLeaf || !hasUsage)
        {
            throw new InvalidDataException($"The {name} certificate must serve only as a TLS {name} and must not be an authority.");
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        _ = chain.ChainPolicy.CustomTrustStore.Add(certificate);
        _ = chain.ChainPolicy.ApplicationPolicy.Add(new(usage));
        chain.ChainPolicy.DisableCertificateDownloads = true;
        if (chain.Build(certificate))
        {
            return;
        }

        var reasons = string.Join(' ', Array.ConvertAll(chain.ChainStatus, static status => status.StatusInformation.Trim()));
        throw new InvalidDataException($"The {name} certificate is not valid: {reasons}");
    }

    /// <summary>Generated JSON contract for exchanging public site identities.</summary>
    [JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
    [JsonSerializable(typeof(PublicSite))]
    internal sealed partial class PublicSiteJson : JsonSerializerContext;
}
