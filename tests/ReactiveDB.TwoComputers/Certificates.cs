// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.TwoComputers;

/// <summary>Owns the separate TLS identities for one participant.</summary>
/// <param name="server">Server certificate.</param>
/// <param name="client">Client certificate.</param>
internal sealed class Certificates(X509Certificate2 server, X509Certificate2 client) : IDisposable
{
    /// <summary>Local server credential filename.</summary>
    private const string ServerFile = "server.pfx";

    /// <summary>Local client credential filename.</summary>
    private const string ClientFile = "client.pfx";

    /// <summary>TLS server authentication enhanced key usage.</summary>
    private const string ServerUsage = "1.3.6.1.5.5.7.3.1";

    /// <summary>TLS client authentication enhanced key usage.</summary>
    private const string ClientUsage = "1.3.6.1.5.5.7.3.2";

    /// <summary>RSA key size for the isolated test TLS identities.</summary>
    private const int KeySize = 2_048;

    /// <summary>Maximum lifetime of a newly issued identity.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(2);

    /// <summary>Clock skew allowed at issuance.</summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    /// <summary>Gets the local server identity or public peer server certificate.</summary>
    public X509Certificate2 Server { get; } = server;

    /// <summary>Gets the local client identity or public peer client certificate.</summary>
    public X509Certificate2 Client { get; } = client;

    /// <summary>Gets the server certificate's DNS name.</summary>
    public string DnsName => Server.GetNameInfo(X509NameType.DnsName, forIssuer: false);

    /// <summary>Gets the transferable representation containing only DER public certificates.</summary>
    public string PublicLine => $"rdb-two-v1.{Convert.ToBase64String(Server.RawData)}.{Convert.ToBase64String(Client.RawData)}";

    /// <summary>Gets the policy for these short-lived identities, which have no revocation service.</summary>
    internal X509RevocationMode RevocationMode { get; } = X509RevocationMode.NoCheck;

    /// <inheritdoc />
    public void Dispose()
    {
        Client.Dispose();
        Server.Dispose();
    }

    /// <summary>Creates or reads a pair of identity files in the local profile.</summary>
    /// <param name="directory">Local identity directory.</param>
    /// <param name="dnsName">DNS identity name.</param>
    /// <param name="time">Clock used for this operation.</param>
    /// <returns>The public identity line.</returns>
    /// <exception cref="ArgumentException">The requested name is not DNS.</exception>
    /// <exception cref="InvalidOperationException">The directory contains a different identity.</exception>
    internal static string Create(string directory, string dnsName, TimeProvider time)
    {
        if (Uri.CheckHostName(dnsName) != UriHostNameType.Dns)
        {
            throw new ArgumentException("Identity requires a DNS name.", nameof(dnsName));
        }

        _ = Directory.CreateDirectory(directory);

        if (File.Exists(Path.Combine(directory, ServerFile)) || File.Exists(Path.Combine(directory, ClientFile)))
        {
            using var existing = Load(directory);

            if (!string.Equals(existing.DnsName, dnsName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"This directory already contains an identity for {existing.DnsName}.");
            }

            return existing.PublicLine;
        }

        var now = time.GetUtcNow();
        using var serverIdentity = Issue(dnsName, ServerUsage, now, isServer: true);
        using var clientIdentity = Issue(dnsName, ClientUsage, now, isServer: false);
        SaveLocalKey(Path.Combine(directory, ServerFile), serverIdentity);
        SaveLocalKey(Path.Combine(directory, ClientFile), clientIdentity);
        using var created = Load(directory);
        return created.PublicLine;
    }

    /// <summary>Loads both private certificates with platform-compatible key storage.</summary>
    /// <param name="directory">Local identity directory.</param>
    /// <returns>The local certificate pair.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Certificates Load(string directory) => Open(
        () => X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(directory, ServerFile), null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable),
        () => X509CertificateLoader.LoadPkcs12FromFile(Path.Combine(directory, ClientFile), null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable));

    /// <summary>Creates a valid client identity that the host has never been given.</summary>
    /// <param name="dnsName">Local participant DNS name.</param>
    /// <param name="time">Clock used for issuance.</param>
    /// <returns>A temporary client certificate and its separate key.</returns>
    internal static X509Certificate2 CreateUntrustedClient(string dnsName, TimeProvider time)
    {
        using var certificate = Issue(dnsName, ClientUsage, time.GetUtcNow(), isServer: false);
        var bytes = certificate.Export(X509ContentType.Pkcs12);

        try
        {
            return X509CertificateLoader.LoadPkcs12(bytes, null, X509KeyStorageFlags.UserKeySet);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>Imports the two public certificates from the peer's line.</summary>
    /// <param name="line">Public peer identity line.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="FormatException">The public identity line is malformed.</exception>
    internal static Certificates Parse(string line)
    {
        var parts = line.Split('.');

        if (parts.Length != 3 || parts[0] != "rdb-two-v1")
        {
            throw new FormatException("Expected the complete public identity line starting with rdb-two-v1.");
        }

        return Open(
            () => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(parts[1])),
            () => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(parts[2])));
    }

    /// <summary>Loads both certificates and discards the first if the second cannot load.</summary>
    /// <param name="openServer">Server certificate loader.</param>
    /// <param name="openClient">Client certificate loader.</param>
    /// <returns>The loaded certificates.</returns>
    private static Certificates Open(Func<X509Certificate2> openServer, Func<X509Certificate2> openClient)
    {
        var serverIdentity = openServer();

        try
        {
            return new(serverIdentity, openClient());
        }
        catch
        {
            serverIdentity.Dispose();
            throw;
        }
    }

    /// <summary>Issues a self-signed identity limited to its TLS role.</summary>
    /// <param name="dnsName">DNS identity name.</param>
    /// <param name="purpose">TLS authentication usage.</param>
    /// <param name="now">Certificate issuance time.</param>
    /// <param name="isServer">Whether the certificate is for a server.</param>
    /// <returns>The generated certificate and key.</returns>
    private static X509Certificate2 Issue(string dnsName, string purpose, DateTimeOffset now, bool isServer)
    {
        using var key = RSA.Create(KeySize);
        var subject = new X500DistinguishedNameBuilder();
        subject.AddCommonName(dnsName);
        subject.AddOrganizationalUnitName(isServer ? "ReactiveDB Acceptance Server" : "ReactiveDB Acceptance Client");
        var request = new CertificateRequest(subject.Build(), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var usage = isServer
            ? X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment
            : X509KeyUsageFlags.DigitalSignature;
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid(purpose) }, true));
        var alternativeName = new SubjectAlternativeNameBuilder();
        alternativeName.AddDnsName(dnsName);
        request.CertificateExtensions.Add(alternativeName.Build());
        return request.CreateSelfSigned(now - ClockSkew, now + Lifetime);
    }

    /// <summary>Saves the PFX locally and clears the temporary key bytes.</summary>
    /// <param name="path">Local output path.</param>
    /// <param name="certificate">Certificate and key to save.</param>
    private static void SaveLocalKey(string path, X509Certificate2 certificate)
    {
        var bytes = certificate.Export(X509ContentType.Pkcs12);

        try
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            file.Write(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
