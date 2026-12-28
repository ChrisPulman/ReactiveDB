// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace FactoryFlows;

/// <summary>Creates a short-lived private certificate authority for the loopback demo.</summary>
internal sealed class DemoCertificates : IDisposable
{
    /// <summary>RSA key length in bits.</summary>
    private const int KeySize = 2048;

    /// <summary>Random serial number length.</summary>
    private const int SerialBytes = 16;

    /// <summary>Root validity on either side of today.</summary>
    private const int RootMarginDays = 3;

    /// <summary>Allowance for clock differences.</summary>
    private const int LeafBackdateDays = 2;

    /// <summary>Initializes a new instance of the <see cref="DemoCertificates"/> class.</summary>
    internal DemoCertificates()
    {
        var now = TimeProvider.System.GetUtcNow();
        using var key = RSA.Create(KeySize);
        var request = new CertificateRequest("CN=FactoryFlows demo root", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.DigitalSignature, true));
        var rootNames = new SubjectAlternativeNameBuilder();
        rootNames.AddDnsName("localhost");
        request.CertificateExtensions.Add(rootNames.Build());
        using var root = request.CreateSelfSigned(now.AddDays(-RootMarginDays), now.AddDays(RootMarginDays));
        Root = ImportForTls(root);
        try
        {
            Server = CreateLeaf(Root, "localhost", true, now);
            try
            {
                ClientA = CreateLeaf(Root, "client-a", false, now);
                try
                {
                    ClientB = CreateLeaf(Root, "client-b", false, now);
                }
                catch
                {
                    ClientA.Dispose();
                    throw;
                }
            }
            catch
            {
                Server.Dispose();
                throw;
            }
        }
        catch
        {
            Root.Dispose();
            throw;
        }
    }

    /// <summary>Gets the private demo root.</summary>
    internal X509Certificate2 Root { get; }

    /// <summary>Gets the localhost server certificate.</summary>
    internal X509Certificate2 Server { get; }

    /// <summary>Gets the first client certificate.</summary>
    internal X509Certificate2 ClientA { get; }

    /// <summary>Gets the second client certificate.</summary>
    internal X509Certificate2 ClientB { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        Root.Dispose();
        Server.Dispose();
        ClientA.Dispose();
        ClientB.Dispose();
    }

    /// <summary>Issues a short-lived certificate for a demo peer.</summary>
    /// <param name="root">The demo certificate authority.</param>
    /// <param name="name">The peer name.</param>
    /// <param name="server">Whether the certificate is for server authentication.</param>
    /// <param name="now">The issuance time.</param>
    /// <returns>The certificate and its private key.</returns>
    private static X509Certificate2 CreateLeaf(X509Certificate2 root, string name, bool server, DateTimeOffset now)
    {
        using var key = RSA.Create(KeySize);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new(server ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.2") }, true));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        request.CertificateExtensions.Add(names.Build());
        using var issued = request.Create(root, now.AddDays(-LeafBackdateDays), now.AddDays(1), RandomNumberGenerator.GetBytes(SerialBytes));
        using var leaf = issued.CopyWithPrivateKey(key);
        return ImportForTls(leaf);
    }

    /// <summary>Imports a certificate for platform-compatible TLS and clears the exported key bytes.</summary>
    /// <param name="certificate">The generated certificate.</param>
    /// <returns>A separately owned certificate with temporary key storage.</returns>
    private static X509Certificate2 ImportForTls(X509Certificate2 certificate)
    {
        var bytes = certificate.Export(X509ContentType.Pkcs12);
        try
        {
            return X509CertificateLoader.LoadPkcs12(bytes, null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
