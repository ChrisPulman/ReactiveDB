// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB;

/// <summary>Creates authenticated TLS streams using platform certificate validation.</summary>
public static class DatabaseLinkTls
{
    /// <summary>Documented SslProtocols enum identifier for the minimum accepted negotiated protocol (TLS 1.2).</summary>
    private const int MinimumProtocol = 3072;

    /// <summary>Bounded revocation URL retrieval interval.</summary>
    private const int RevocationTimeoutSeconds = 5;

    /// <summary>Authenticates a client, validating the target hostname and server trust chain.</summary>
    /// <param name="transport">Owned duplex transport, including loopback or a connected network stream.</param>
    /// <param name="targetHost">Expected certificate DNS name.</param>
    /// <param name="certificate">Client certificate with private key.</param>
    /// <param name="trustedRoots">Private PKI roots; null uses platform trust.</param>
    /// <param name="cancellationToken">Handshake cancellation.</param>
    /// <returns>An encrypted, mutually authenticated stream. Dispose after use.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<SslStream> ConnectAsync(
        Stream transport,
        string targetHost,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        CancellationToken cancellationToken) =>
        ConnectAsync(transport, targetHost, certificate, trustedRoots, X509RevocationMode.Online, cancellationToken);

    /// <summary>Authenticates a client, validating the target hostname and server trust chain.</summary>
    /// <param name="transport">Owned duplex transport, including loopback or a connected network stream.</param>
    /// <param name="targetHost">Expected certificate DNS name.</param>
    /// <param name="certificate">Client certificate with private key.</param>
    /// <param name="trustedRoots">Private PKI roots; null uses platform trust.</param>
    /// <param name="revocationMode">Online by default. NoCheck requires an explicit private PKI policy decision.</param>
    /// <param name="cancellationToken">Handshake cancellation.</param>
    /// <returns>An encrypted, mutually authenticated stream. Dispose after use.</returns>
    public static async Task<SslStream> ConnectAsync(
        Stream transport,
        string targetHost,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetHost);
        CheckCertificate(certificate);
        var stream = new OwnedClientSslStream(transport);
        var authenticated = false;
        try
        {
            var options = ClientOptions(certificate, trustedRoots, revocationMode);
            options.TargetHost = targetHost;
            await stream.AuthenticateAsClientAsync(options, cancellationToken).ConfigureAwait(false);
            CheckSession(stream);
            authenticated = true;
            return stream;
        }
        finally
        {
            if (!authenticated)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Authenticates a server and requires a trusted client certificate.</summary>
    /// <param name="transport">Owned duplex transport.</param>
    /// <param name="certificate">Server certificate with private key.</param>
    /// <param name="trustedRoots">Private PKI roots; null uses platform trust.</param>
    /// <param name="cancellationToken">Handshake cancellation.</param>
    /// <returns>An encrypted, mutually authenticated stream. Dispose after use.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<SslStream> AcceptAsync(
        Stream transport,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        CancellationToken cancellationToken) =>
        AcceptAsync(transport, certificate, trustedRoots, X509RevocationMode.Online, cancellationToken);

    /// <summary>Authenticates a server and requires a trusted client certificate.</summary>
    /// <param name="transport">Owned duplex transport.</param>
    /// <param name="certificate">Server certificate with private key.</param>
    /// <param name="trustedRoots">Private PKI roots; null uses platform trust.</param>
    /// <param name="revocationMode">Online by default.</param>
    /// <param name="cancellationToken">Handshake cancellation.</param>
    /// <returns>An encrypted, mutually authenticated stream. Dispose after use.</returns>
    public static async Task<SslStream> AcceptAsync(
        Stream transport,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken)
    {
        CheckCertificate(certificate);
        var stream = new SslStream(transport, false);
        var authenticated = false;
        try
        {
            await stream.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions
            {
                ServerCertificate = certificate,
                ClientCertificateRequired = true,
                CertificateChainPolicy = Policy(trustedRoots, revocationMode, "1.3.6.1.5.5.7.3.2"),
                EnabledSslProtocols = SslProtocols.None,
                AllowRenegotiation = false,
            },
                cancellationToken).ConfigureAwait(false);
            CheckSession(stream);
            authenticated = true;
            return stream;
        }
        finally
        {
            if (!authenticated)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Builds the strict client settings of every link. The transport supplies the expected server name.</summary>
    /// <param name="certificate">Client certificate with private key.</param>
    /// <param name="trustedRoots">Private PKI roots; null uses platform trust.</param>
    /// <param name="revocationMode">Certificate revocation policy.</param>
    /// <returns>New settings without callbacks that could skip a check.</returns>
    /// <exception cref="ArgumentException">Private key is missing.</exception>
    internal static SslClientAuthenticationOptions ClientOptions(X509Certificate2 certificate, X509Certificate2Collection? trustedRoots, X509RevocationMode revocationMode)
    {
        CheckCertificate(certificate);
        return new()
        {
            ClientCertificates = [certificate],
            CertificateChainPolicy = Policy(trustedRoots, revocationMode, "1.3.6.1.5.5.7.3.1"),
            EnabledSslProtocols = SslProtocols.None,
            AllowRenegotiation = false,

            // A resumed session does not present the client certificate again. .NET 10 on Linux then reports no mutual authentication.
            AllowTlsResume = false,
        };
    }

    /// <summary>Rejects incomplete authentication and obsolete negotiated protocols.</summary>
    /// <param name="stream">Authenticated TLS stream.</param>
    /// <exception cref="AuthenticationException">Peer authentication or protocol is insufficient.</exception>
    internal static void CheckSession(SslStream stream)
    {
        if (!IsSecure(stream))
        {
            throw new AuthenticationException("A mutually authenticated TLS 1.2 or later session is required.");
        }
    }

    /// <summary>Checks the authentication and the negotiated protocol of a session.</summary>
    /// <param name="stream">TLS stream.</param>
    /// <returns>Whether both peers proved their identity over an accepted protocol.</returns>
    internal static bool IsSecure(SslStream stream) =>
        stream.IsAuthenticated && stream.IsEncrypted && stream.IsSigned
        && stream.IsMutuallyAuthenticated && stream.RemoteCertificate is not null
        && (int)stream.SslProtocol >= MinimumProtocol;

    /// <summary>Checks local key availability before taking transport ownership.</summary>
    /// <param name="certificate">Local certificate.</param>
    /// <exception cref="ArgumentException">Private key is missing.</exception>
    private static void CheckCertificate(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (!certificate.HasPrivateKey)
        {
            throw new ArgumentException("The local certificate must contain its private key.", nameof(certificate));
        }
    }

    /// <summary>Builds a strict per-connection chain policy without bypassing hostname validation.</summary>
    /// <param name="roots">Optional custom roots.</param>
    /// <param name="revocation">Revocation policy.</param>
    /// <param name="usage">Required certificate usage.</param>
    /// <returns>Strict chain policy.</returns>
    private static X509ChainPolicy Policy(X509Certificate2Collection? roots, X509RevocationMode revocation, string usage)
    {
        var policy = new X509ChainPolicy
        {
            RevocationMode = revocation,
            VerificationFlags = X509VerificationFlags.NoFlag,
            DisableCertificateDownloads = true,
            UrlRetrievalTimeout = TimeSpan.FromSeconds(RevocationTimeoutSeconds),
        };
        _ = policy.ApplicationPolicy.Add(new(usage));
        if (roots is not null)
        {
            policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            policy.CustomTrustStore.AddRange(roots);
        }

        return policy;
    }

    /// <summary>A client TLS stream that owns the certificate object exposed by SslStream.</summary>
    /// <param name="transport">The connected transport owned by this stream.</param>
    private sealed class OwnedClientSslStream(Stream transport) : SslStream(transport, leaveInnerStreamOpen: false)
    {
        /// <summary>The peer certificate exposed by the base stream.</summary>
        private X509Certificate? _remoteCertificate;

        /// <summary>Whether the exposed peer certificate has been disposed.</summary>
        private int _remoteCertificateDisposed;

        /// <summary>Gets and records the peer certificate instance exposed by the base stream.</summary>
        public override X509Certificate? RemoteCertificate
        {
            get
            {
                var certificate = base.RemoteCertificate;
                if (certificate is not null)
                {
                    _ = Interlocked.CompareExchange(ref _remoteCertificate, certificate, null);
                }

                return certificate;
            }
        }

        /// <inheritdoc />
        public override async ValueTask DisposeAsync()
        {
            try
            {
                await base.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                DisposeRemoteCertificate();
                GC.SuppressFinalize(this);
            }
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            try
            {
                base.Dispose(disposing);
            }
            finally
            {
                if (disposing)
                {
                    DisposeRemoteCertificate();
                }
            }
        }

        /// <summary>Disposes the peer certificate exactly once.</summary>
        private void DisposeRemoteCertificate()
        {
            if (Interlocked.Exchange(ref _remoteCertificateDisposed, 1) == 0)
            {
                Interlocked.Exchange(ref _remoteCertificate, null)?.Dispose();
            }
        }
    }
}
