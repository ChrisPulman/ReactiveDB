// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace FactorySites;

/// <summary>Creates certificates for the factory sites.</summary>
internal static class Provision
{
    /// <summary>Private server identity file.</summary>
    internal const string ServerFile = "server.pfx";

    /// <summary>Private client identity file.</summary>
    internal const string ClientFile = "client.pfx";

    /// <summary>Shared lab root file.</summary>
    internal const string RootFile = "root.cer";

    /// <summary>TLS server authentication usage.</summary>
    internal const string ServerUsage = "1.3.6.1.5.5.7.3.1";

    /// <summary>TLS client authentication usage.</summary>
    internal const string ClientUsage = "1.3.6.1.5.5.7.3.2";

    /// <summary>Clock difference in minutes that a new certificate tolerates.</summary>
    private const int SkewMinutes = -5;

    /// <summary>Writes one demo trust root and distinct server and client identities for each role.</summary>
    /// <param name="directory">A new directory to create.</param>
    /// <param name="central">The central server DNS name.</param>
    /// <param name="a">The factory A server DNS name.</param>
    /// <param name="b">The factory B server DNS name.</param>
    /// <returns>The SHA256 client certificate fingerprints indexed by role.</returns>
    /// <exception cref="IOException">The target already exists.</exception>
    /// <exception cref="ArgumentException">A hostname is invalid.</exception>
    internal static Dictionary<string, string> Create(string directory, string central, string a, string b)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var fullPath = Path.GetFullPath(directory);
        if (Path.Exists(fullPath))
        {
            throw new IOException($"The certificate output path already exists: {fullPath}");
        }

        var roles = new[]
        {
            (Name: "central", Host: central, Password: ReadPassword(SiteConfig.PasswordVariable("central"))),
            (Name: "a", Host: a, Password: ReadPassword(SiteConfig.PasswordVariable("a"))),
            (Name: "b", Host: b, Password: ReadPassword(SiteConfig.PasswordVariable("b"))),
        };

        foreach (var role in roles)
        {
            if (Uri.CheckHostName(role.Host) != UriHostNameType.Dns)
            {
                throw new ArgumentException($"The {role.Name} server name must be a DNS name.");
            }
        }

        const int lifetimeDays = 7;
        var notBefore = TimeProvider.System.GetUtcNow().AddMinutes(SkewMinutes);
        var notAfter = notBefore.AddDays(lifetimeDays);
        using var rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var rootRequest = new CertificateRequest("CN=FactorySites disposable lab root", rootKey, HashAlgorithmName.SHA256);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        rootRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(rootRequest.PublicKey, false));
        using var root = rootRequest.CreateSelfSigned(notBefore, notAfter.AddDays(1));
        var rootBytes = root.Export(X509ContentType.Cert);
        var fingerprints = new Dictionary<string, string>(StringComparer.Ordinal);
        CreatePrivateDirectory(fullPath);
        foreach (var role in roles)
        {
            var rolePath = Path.Combine(fullPath, role.Name);
            _ = Directory.CreateDirectory(rolePath);
            WriteIgnoreFile(rolePath);
            File.WriteAllBytes(Path.Combine(rolePath, RootFile), rootBytes);
            using var server = CreateLeaf(root, role.Name, role.Host, true, notBefore, notAfter);
            using var client = CreateLeaf(root, role.Name, role.Host, false, notBefore, notAfter);
            WriteIdentity(Path.Combine(rolePath, ServerFile), server, role.Password);
            WriteIdentity(Path.Combine(rolePath, ClientFile), client, role.Password);
            fingerprints.Add(role.Name, client.GetCertHashString(HashAlgorithmName.SHA256));
        }

        return fingerprints;
    }

    /// <summary>Creates the two self-signed identities of one enrolled site. Both private keys stay in its directory.</summary>
    /// <param name="directory">A new directory to create.</param>
    /// <param name="role">Site name.</param>
    /// <param name="host">Server DNS name.</param>
    /// <returns>The public server and client certificates as Base64 DER.</returns>
    /// <exception cref="IOException">The target already exists.</exception>
    /// <exception cref="ArgumentException">The hostname is invalid.</exception>
    internal static (string Server, string Client) CreateSite(string directory, string role, string host)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var fullPath = Path.GetFullPath(directory);
        if (Path.Exists(fullPath))
        {
            throw new IOException($"The site directory already exists: {fullPath}");
        }

        if (Uri.CheckHostName(host) != UriHostNameType.Dns)
        {
            throw new ArgumentException($"The {role} server name must be a DNS name.");
        }

        const int lifetimeDays = 90;
        var password = ReadPassword(SiteConfig.PasswordVariable(role));
        var notBefore = TimeProvider.System.GetUtcNow().AddMinutes(SkewMinutes);
        var notAfter = notBefore.AddDays(lifetimeDays);
        using var server = CreateLeaf(null, role, host, true, notBefore, notAfter);
        using var client = CreateLeaf(null, role, host, false, notBefore, notAfter);
        CreatePrivateDirectory(fullPath);
        WriteIgnoreFile(fullPath);
        WriteIdentity(Path.Combine(fullPath, ServerFile), server, password);
        WriteIdentity(Path.Combine(fullPath, ClientFile), client, password);
        return (Convert.ToBase64String(server.RawData), Convert.ToBase64String(client.RawData));
    }

    /// <summary>Creates a directory that only its owner can open where the platform supports file modes.</summary>
    /// <param name="path">Directory to create.</param>
    private static void CreatePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = Directory.CreateDirectory(path);
        }
        else
        {
            _ = Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Keeps the keys and the database of a site out of Git.</summary>
    /// <param name="directory">Site directory.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteIgnoreFile(string directory) => File.WriteAllText(Path.Combine(directory, ".gitignore"), "*\n");

    /// <summary>Reads a private bundle password from the environment.</summary>
    /// <param name="name">Variable name.</param>
    /// <returns>Nonempty password.</returns>
    /// <exception cref="InvalidOperationException">The secret was absent.</exception>
    private static string ReadPassword(string name)
    {
        var password = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(password)
            ? throw new InvalidOperationException($"Set {name} to a nonempty password before provisioning certificates.")
            : password;
    }

    /// <summary>Issues a single-purpose identity.</summary>
    /// <param name="root">Temporary signing authority, or null for a self-signed identity.</param>
    /// <param name="role">Site name.</param>
    /// <param name="host">Server name.</param>
    /// <param name="server">Selects server or client usage.</param>
    /// <param name="notBefore">Validity start.</param>
    /// <param name="notAfter">Expiry.</param>
    /// <returns>Private identity.</returns>
    private static X509Certificate2 CreateLeaf(X509Certificate2? root, string role, string host, bool server, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        const int serialLength = 16;
        var request = new CertificateRequest($"CN=FactorySites {role} {(server ? "server" : "client")}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new(server ? ServerUsage : ClientUsage) }, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        if (server)
        {
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName(host);
            request.CertificateExtensions.Add(names.Build());
        }

        if (root is null)
        {
            return request.CreateSelfSigned(notBefore, notAfter);
        }

        using var certificate = request.Create(root, notBefore, notAfter, RandomNumberGenerator.GetBytes(serialLength));
        return certificate.CopyWithPrivateKey(key);
    }

    /// <summary>Exports an encrypted PFX.</summary>
    /// <param name="path">Bundle file.</param>
    /// <param name="certificate">Private identity.</param>
    /// <param name="password">Bundle password.</param>
    private static void WriteIdentity(string path, X509Certificate2 certificate, string password)
    {
        var bytes = certificate.Export(X509ContentType.Pfx, password);
        try
        {
            File.WriteAllBytes(path, bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
