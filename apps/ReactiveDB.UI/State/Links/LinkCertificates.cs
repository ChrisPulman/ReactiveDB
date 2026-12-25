// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Data.Links;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.State.Links;

/// <summary>
/// The certificates with which this computer shares databases: an authority that signs, and the identity of this computer. They are created
/// when they are needed first and serve every shared database. Methods read and write files, so call them on a worker thread.
/// </summary>
/// <param name="files">Storage.</param>
internal sealed class LinkCertificates(LinkFiles files) : IDisposable
{
    /// <summary>Days before its end from which a certificate needs attention.</summary>
    internal const int WarningDays = 30;

    /// <summary>File of the authority with its private key.</summary>
    private const string AuthorityFile = "authority.pfx";

    /// <summary>File of the identity of this computer with its private key.</summary>
    private const string ServerFile = "server.pfx";

    /// <summary>Protects the certificates.</summary>
    private readonly Lock _gate = new();

    /// <summary>Gets a signal raised after a certificate was replaced, on a worker thread.</summary>
    internal Signal<RxVoid> Changed { get; } = new();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Changed.Dispose();

    /// <summary>Reads the certificate of the authority.</summary>
    /// <returns>An owned certificate, or null when there is none yet.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal X509Certificate2? Authority() => Read(AuthorityFile);

    /// <summary>Reads the identity of this computer.</summary>
    /// <returns>An owned certificate with its private key, or null when there is none yet.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal X509Certificate2? Server() => Read(ServerFile);

    /// <summary>Creates the certificates that are missing and leaves the others as they are.</summary>
    internal void Ensure()
    {
        var created = false;
        lock (_gate)
        {
            using var authority = Authority() ?? Create();
            using var server = Server();
            if (server is null)
            {
                Issue(authority);
                created = true;
            }
        }

        if (created)
        {
            Changed.OnNext(RxVoid.Default);
        }
    }

    /// <summary>Creates a new authority and a new identity. Every earlier invitation stops working.</summary>
    internal void Replace()
    {
        lock (_gate)
        {
            using var authority = Create();
            Issue(authority);
        }

        Changed.OnNext(RxVoid.Default);
    }

    /// <summary>Creates a new identity of this computer from the present authority. Invitations continue to work.</summary>
    /// <exception cref="InvalidOperationException">The private key of the authority is not on this computer.</exception>
    internal void Renew()
    {
        lock (_gate)
        {
            using var authority = Signing();
            Issue(authority);
        }

        Changed.OnNext(RxVoid.Default);
    }

    /// <summary>Creates a certificate for a client.</summary>
    /// <param name="name">Name of the person or computer.</param>
    /// <param name="days">Validity.</param>
    /// <returns>An owned certificate with its private key.</returns>
    /// <exception cref="InvalidOperationException">The private key of the authority is not on this computer.</exception>
    internal X509Certificate2 Invite(string name, int days)
    {
        lock (_gate)
        {
            using var authority = Signing();
            return LinkIssuer.IssueClient(authority, name, days, TimeProvider.System.GetUtcNow());
        }
    }

    /// <summary>Checks that a client with this certificate can connect.</summary>
    /// <param name="client">Certificate of the client.</param>
    /// <returns>Fingerprint of the authority.</returns>
    /// <exception cref="InvalidOperationException">The authority of this computer has not signed it for clients, or it has expired.</exception>
    internal string CheckClient(X509Certificate2 client)
    {
        const string problem = "This client could never connect, because the certificate authority of this computer has not signed its certificate, or the certificate has expired.";
        Ensure();
        using var authority = Authority()!;
        Check(authority, client, LinkIssuer.ClientUsage, problem);
        return LinkFingerprint.Of(authority);
    }

    /// <summary>Uses certificates from elsewhere, for example from another computer or a company.</summary>
    /// <param name="authority">Authority, with or without its private key. Without it, clients cannot be invited here.</param>
    /// <param name="server">Identity of this computer with its private key, or null to create one.</param>
    /// <exception cref="InvalidOperationException">The two certificates do not belong together, or one cannot be used.</exception>
    internal void Import(X509Certificate2 authority, X509Certificate2? server)
    {
        if (authority.Extensions["2.5.29.19"] is not X509BasicConstraintsExtension { CertificateAuthority: true })
        {
            throw new InvalidOperationException("The first file is not a certificate authority. Choose the certificate that signed the others.");
        }

        if (authority.NotAfter < TimeProvider.System.GetLocalNow())
        {
            throw new InvalidOperationException($"The certificate authority expired on {authority.NotAfter:yyyy-MM-dd}. Choose a newer one, or create a new authority here.");
        }

        lock (_gate)
        {
            if (server is not null)
            {
                Check(authority, server, LinkIssuer.ServerUsage, "The certificate of this computer cannot be used with this authority.");
            }
            else if (!authority.HasPrivateKey)
            {
                throw new InvalidOperationException("The authority has no private key here, so it cannot create the certificate of this computer. Choose that certificate too.");
            }

            Write(AuthorityFile, authority);
            if (server is null)
            {
                Issue(authority);
            }
            else
            {
                Write(ServerFile, server);
            }
        }

        Changed.OnNext(RxVoid.Default);
    }

    /// <summary>Checks that an authority signed a certificate for a purpose.</summary>
    /// <param name="authority">Authority.</param>
    /// <param name="certificate">Certificate.</param>
    /// <param name="usage">Purpose.</param>
    /// <param name="problem">Text for the user when it did not.</param>
    /// <exception cref="InvalidOperationException">It did not, or the certificate has expired.</exception>
    private static void Check(X509Certificate2 authority, X509Certificate2 certificate, string usage, string problem)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        _ = chain.ChainPolicy.CustomTrustStore.Add(authority);
        _ = chain.ChainPolicy.ApplicationPolicy.Add(new(usage));
        _ = chain.Build(certificate);
        foreach (var status in chain.ChainStatus)
        {
            // A private authority usually publishes no list of revoked certificates. One that does is asked.
            if (status.Status is not (X509ChainStatusFlags.RevocationStatusUnknown or X509ChainStatusFlags.OfflineRevocation))
            {
                throw new InvalidOperationException($"{problem} {status.StatusInformation.Trim()}");
            }
        }
    }

    /// <summary>Creates and stores an authority.</summary>
    /// <returns>The owned authority.</returns>
    private X509Certificate2 Create()
    {
        var authority = LinkIssuer.CreateAuthority($"ReactiveDB on {Environment.MachineName}", TimeProvider.System.GetUtcNow());
        Write(AuthorityFile, authority);
        return authority;
    }

    /// <summary>Creates and stores the identity of this computer.</summary>
    /// <param name="authority">Authority with its private key.</param>
    private void Issue(X509Certificate2 authority)
    {
        List<string> hosts = [LinkAddresses.Localhost, .. LinkAddresses.Hosts(true), .. LinkAddresses.Hosts(false)];
        using var server = LinkIssuer.IssueServer(authority, Environment.MachineName, hosts, TimeProvider.System.GetUtcNow());
        Write(ServerFile, server);
    }

    /// <summary>Reads the authority for signing.</summary>
    /// <returns>The owned authority.</returns>
    /// <exception cref="InvalidOperationException">Its private key is not on this computer.</exception>
    private X509Certificate2 Signing()
    {
        var authority = Authority() ?? Create();
        if (authority.HasPrivateKey)
        {
            return authority;
        }

        authority.Dispose();
        throw new InvalidOperationException("The private key of the authority is not on this computer. Let its owner create the certificate, then add the client by its certificate file.");
    }

    /// <summary>Reads a certificate.</summary>
    /// <param name="name">File name.</param>
    /// <returns>The owned certificate, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private X509Certificate2? Read(string name) => files.Read(name) is { } bytes ? LinkKeyFile.Read(bytes, string.Empty) : null;

    /// <summary>Stores a certificate. Only the owner can read the file, so it needs no password.</summary>
    /// <param name="name">File name.</param>
    /// <param name="certificate">Certificate.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Write(string name, X509Certificate2 certificate) => files.Write(name, LinkKeyFile.Write(certificate, string.Empty));
}
