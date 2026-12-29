// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.Tracing;
using System.IO.Pipes;
using System.Net.Security;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks that .NET cannot close the Windows credential of a link between two of its connections.</summary>
public sealed class LinkCredentialTests
{
    /// <summary>.NET closes unused credentials whenever this many were added.</summary>
    private const int Purge = 32;

    /// <summary>Bytes that fit into the pipe, so that no end waits for the other one after the handshake.</summary>
    private const int BufferSize = 1 << 16;

    /// <summary>Key size.</summary>
    private const int KeySize = 2048;

    /// <summary>The credential of a finished connection is closed by the certificates of others, unless it is held. A later connection then needs a new one.</summary>
    /// <param name="isHeld">Whether both sides hold their credentials.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task HeldCredentialsStayOpen(bool isHeld)
    {
        using var certificates = new LinkCertificates();
        using var client = isHeld ? await LinkCredential.HoldClientAsync(certificates.Client, X509RevocationMode.NoCheck) : null;
        using var server = isHeld ? await LinkCredential.HoldServerAsync(certificates.Server) : null;
        await Assert.That((client?.IsHeld, server?.IsHeld)).IsEqualTo(isHeld ? (OperatingSystem.IsWindows(), OperatingSystem.IsWindows()) : (null, null));
        var needsNew = !isHeld && OperatingSystem.IsWindows();
        await Assert.That(await NeedsNewAsync(certificates.Client, certificates.Server, certificates.Root)).IsEqualTo(needsNew);
        using var key = RSA.Create(KeySize);
        for (var index = 0; index < Purge; index++)
        {
            using var other = Create(key);
            _ = await NeedsNewAsync(other, other, other);
        }

        await Assert.That(await NeedsNewAsync(certificates.Client, certificates.Server, certificates.Root)).IsEqualTo(needsNew);
    }

    /// <summary>Opens and closes a connection as a link does.</summary>
    /// <param name="client">Certificate of the client.</param>
    /// <param name="server">Certificate of the server.</param>
    /// <param name="root">Authority of both.</param>
    /// <returns>Whether any of its ends had to open a new credential.</returns>
    private static async Task<bool> NeedsNewAsync(X509Certificate2 client, X509Certificate2 server, X509Certificate2 root)
    {
        using var openings = new Openings();
        openings.Follow();

        // On macOS, the pipe is a file in a folder with a long path, and the complete path has a limit of 104 characters.
        var name = $"rdb-{Guid.NewGuid():N}";
        using var limit = new CancellationTokenSource(TestHangGuard.Duration);
        var accepting = AcceptAsync(new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, BufferSize, BufferSize), server, root, limit.Token);
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(limit.Token);
        await using var asking = await DatabaseLinkTls.ConnectAsync(pipe, LinkAddresses.Localhost, client, [root], X509RevocationMode.NoCheck, limit.Token);
        await using var answering = await accepting;
        return asking.IsMutuallyAuthenticated && answering.IsMutuallyAuthenticated && openings.Any;
    }

    /// <summary>Creates a certificate for both sides of a connection. A key is used again, because only another certificate needs another credential.</summary>
    /// <param name="key">Key.</param>
    /// <returns>A certificate that is its own authority.</returns>
    private static X509Certificate2 Create(RSA key)
    {
        var request = new CertificateRequest($"CN={LinkAddresses.Localhost}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new(LinkIssuer.ServerUsage), new(LinkIssuer.ClientUsage)], true));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(LinkAddresses.Localhost);
        request.CertificateExtensions.Add(names.Build());
        var now = TimeProvider.System.GetUtcNow();
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        return LinkKeyFile.Read(certificate.Export(X509ContentType.Pkcs12), null);
    }

    /// <summary>Accepts one connection.</summary>
    /// <param name="pipe">Open pipe.</param>
    /// <param name="server">Certificate of the server.</param>
    /// <param name="root">Authority of the client.</param>
    /// <param name="cancellationToken">Ends the attempt.</param>
    /// <returns>The end of the server, which owns the pipe.</returns>
    private static async Task<SslStream> AcceptAsync(NamedPipeServerStream pipe, X509Certificate2 server, X509Certificate2 root, CancellationToken cancellationToken)
    {
        await pipe.WaitForConnectionAsync(cancellationToken);
        return await DatabaseLinkTls.AcceptAsync(pipe, server, [root], X509RevocationMode.NoCheck, cancellationToken);
    }

    /// <summary>Notices new credentials of the connections that it follows, as .NET reports them. Those of other tests do not count.</summary>
    private sealed class Openings : EventListener
    {
        /// <summary>Instance that belongs to the running work.</summary>
        private static readonly AsyncLocal<Openings?> Current = new();

        /// <summary>Whether a credential was opened.</summary>
        private volatile bool _any;

        /// <summary>Gets a value indicating whether a credential was opened.</summary>
        internal bool Any => _any;

        /// <summary>Notices the connections that the caller starts from now on.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Follow() => Current.Value = this;

        /// <inheritdoc/>
        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "Private.InternalDiagnostics.System.Net.Security")
            {
                EnableEvents(eventSource, EventLevel.Informational, EventKeywords.All);
            }
        }

        /// <inheritdoc/>
        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (Current.Value == this && eventData.Payload?.Contains("AcquireCredentialsHandle") is true)
            {
                _any = true;
            }
        }
    }
}
