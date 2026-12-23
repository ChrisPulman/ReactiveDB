// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Short-lived private authority with a server and a client certificate.</summary>
internal sealed class LinkCertificates : IDisposable
{
    /// <summary>Password of the client file.</summary>
    internal const string Password = "fixture";

    /// <summary>Key size.</summary>
    private const int KeySize = 2048;

    /// <summary>Serial number length.</summary>
    private const int SerialLength = 16;

    /// <summary>Days before and after issuance during which the authority is valid.</summary>
    private const int AuthorityDays = 3;

    /// <summary>Issuance time.</summary>
    private readonly DateTimeOffset _now = TimeProvider.System.GetUtcNow();

    /// <summary>Initializes a new instance of the <see cref="LinkCertificates"/> class.</summary>
    internal LinkCertificates()
    {
        using var key = RSA.Create(KeySize);
        var request = new CertificateRequest("CN=UI link root", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        Root = request.CreateSelfSigned(_now.AddDays(-AuthorityDays), _now.AddDays(AuthorityDays));
        Server = Issue("localhost", "1.3.6.1.5.5.7.3.1");
        Client = Issue("device", "1.3.6.1.5.5.7.3.2");
    }

    /// <summary>Gets the authority.</summary>
    internal X509Certificate2 Root { get; }

    /// <summary>Gets the server certificate.</summary>
    internal X509Certificate2 Server { get; }

    /// <summary>Gets the client certificate.</summary>
    internal X509Certificate2 Client { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        Root.Dispose();
        Server.Dispose();
        Client.Dispose();
    }

    /// <summary>Issues a certificate.</summary>
    /// <param name="name">DNS name.</param>
    /// <param name="usage">Extended key usage.</param>
    /// <returns>A certificate with its key.</returns>
    private X509Certificate2 Issue(string name, string usage)
    {
        using var key = RSA.Create(KeySize);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new(usage)], true));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        request.CertificateExtensions.Add(names.Build());
        using var issued = request.Create(Root, _now.AddDays(-1), _now.AddDays(1), RandomNumberGenerator.GetBytes(SerialLength));
        using var certificate = issued.CopyWithPrivateKey(key);

        // Windows refuses to write the client file unless its key is imported as exportable.
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable);
    }
}
