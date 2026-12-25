// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Creates the certificates of database links. The private keys can be exported, so that the owner can move them.</summary>
internal static class LinkIssuer
{
    /// <summary>Days for which an authority is valid. Every certificate that it signed ends with it at the latest.</summary>
    internal const int AuthorityDays = 3650;

    /// <summary>Days for which the certificate of a server is valid. Several operating systems refuse longer ones.</summary>
    internal const int ServerDays = 820;

    /// <summary>Purpose of the certificate of a server.</summary>
    internal const string ServerUsage = "1.3.6.1.5.5.7.3.1";

    /// <summary>Purpose of the certificate of a client.</summary>
    internal const string ClientUsage = "1.3.6.1.5.5.7.3.2";

    /// <summary>Key size of an authority, which has to last longer than the others.</summary>
    private const int AuthorityKey = 3072;

    /// <summary>Key size of servers and clients.</summary>
    private const int LeafKey = 2048;

    /// <summary>Length of a serial number.</summary>
    private const int SerialLength = 16;

    /// <summary>Tolerated difference between the clocks of two computers.</summary>
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromHours(1);

    /// <summary>Creates a certificate authority.</summary>
    /// <param name="name">Name shown in every certificate that it signs.</param>
    /// <param name="now">Present time.</param>
    /// <returns>The authority with its private key.</returns>
    internal static X509Certificate2 CreateAuthority(string name, DateTimeOffset now)
    {
        using var key = RSA.Create(AuthorityKey);
        var request = new CertificateRequest(NameOf(name), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        using var certificate = request.CreateSelfSigned(now - ClockTolerance, now.AddDays(AuthorityDays));
        return Portable(certificate);
    }

    /// <summary>Creates the certificate that proves the identity of a computer that shares databases.</summary>
    /// <param name="authority">Authority with its private key.</param>
    /// <param name="name">Name of the computer.</param>
    /// <param name="hosts">Host names and network addresses under which clients reach it.</param>
    /// <param name="now">Present time.</param>
    /// <returns>The certificate with its private key.</returns>
    internal static X509Certificate2 IssueServer(X509Certificate2 authority, string name, IReadOnlyList<string> hosts, DateTimeOffset now)
    {
        var names = new SubjectAlternativeNameBuilder();
        foreach (var host in hosts)
        {
            if (IPAddress.TryParse(host, out var address))
            {
                names.AddIpAddress(address);
            }
            else
            {
                names.AddDnsName(host);
            }
        }

        return Issue(authority, name, ServerUsage, names, now, ServerDays);
    }

    /// <summary>Creates the certificate that lets somebody use shared databases.</summary>
    /// <param name="authority">Authority with its private key.</param>
    /// <param name="name">Name of the person or computer.</param>
    /// <param name="days">Validity.</param>
    /// <param name="now">Present time.</param>
    /// <returns>The certificate with its private key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static X509Certificate2 IssueClient(X509Certificate2 authority, string name, int days, DateTimeOffset now) => Issue(authority, name, ClientUsage, null, now, days);

    /// <summary>Signs a certificate.</summary>
    /// <param name="authority">Authority with its private key.</param>
    /// <param name="name">Subject.</param>
    /// <param name="usage">Purpose.</param>
    /// <param name="hosts">Host names, or null.</param>
    /// <param name="now">Present time.</param>
    /// <param name="days">Validity, which is cut at the end of the authority.</param>
    /// <returns>The certificate with its private key.</returns>
    private static X509Certificate2 Issue(X509Certificate2 authority, string name, string usage, SubjectAlternativeNameBuilder? hosts, DateTimeOffset now, int days)
    {
        using var key = RSA.Create(LeafKey);
        var request = new CertificateRequest(NameOf(name), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new(usage)], true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        if (hosts is not null)
        {
            request.CertificateExtensions.Add(hosts.Build());
        }

        var start = Later(now - ClockTolerance, authority.NotBefore);
        var end = Earlier(now.AddDays(days), authority.NotAfter);
        using var issued = request.Create(authority, start, end, RandomNumberGenerator.GetBytes(SerialLength));
        using var certificate = issued.CopyWithPrivateKey(key);
        return Portable(certificate);
    }

    /// <summary>Selects the later of two times.</summary>
    /// <param name="first">Time.</param>
    /// <param name="second">Limit of the authority.</param>
    /// <returns>The later one.</returns>
    private static DateTimeOffset Later(DateTimeOffset first, DateTime second) => first > second ? first : second;

    /// <summary>Selects the earlier of two times.</summary>
    /// <param name="first">Time.</param>
    /// <param name="second">Limit of the authority.</param>
    /// <returns>The earlier one.</returns>
    private static DateTimeOffset Earlier(DateTimeOffset first, DateTime second) => first < second ? first : second;

    /// <summary>Writes a name with every character that a person can type.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The distinguished name.</returns>
    private static X500DistinguishedName NameOf(string name)
    {
        var builder = new X500DistinguishedNameBuilder();
        builder.AddCommonName(name);
        return builder.Build();
    }

    /// <summary>Imports a new key again. Windows can use it for encrypted connections only after that.</summary>
    /// <param name="certificate">Certificate with its private key.</param>
    /// <returns>The usable certificate.</returns>
    private static X509Certificate2 Portable(X509Certificate2 certificate)
    {
        var bytes = certificate.Export(X509ContentType.Pkcs12);
        try
        {
            return LinkKeyFile.Read(bytes, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
