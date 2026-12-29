// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Pipes;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.UI.Data.Links;

/// <summary>
/// Keeps the Windows credential of a certificate open. .NET shares credentials between connections and closes unused ones whenever 32 more
/// were added. A handshake that has just found such a credential then fails with an <see cref="ObjectDisposedException"/>. A credential that
/// an open connection uses is never closed, so this instance holds one connection inside the process.
/// </summary>
internal sealed class LinkCredential : IDisposable
{
    /// <summary>Name in the certificate of the other end.</summary>
    private const string PeerName = "localhost";

    /// <summary>Key size of the other end.</summary>
    private const int KeySize = 2048;

    /// <summary>Bytes that fit into the pipe. Without space there, the last message of an end waits until the other one reads again, which it never does.</summary>
    private const int BufferSize = 1 << 16;

    /// <summary>Longest wait for both ends. A link works without a held credential, so it must not wait for one that cannot be had.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>Certificate of the other end, created once.</summary>
    private static readonly Lazy<X509Certificate2> Peer = new(CreatePeer);

    /// <summary>Both ends of the connection, or empty when nothing has to be held.</summary>
    private readonly SslStream[] _ends;

    /// <summary>Initializes a new instance of the <see cref="LinkCredential"/> class.</summary>
    /// <param name="ends">Owned ends.</param>
    private LinkCredential(params SslStream[] ends) => _ends = ends;

    /// <summary>Gets a value indicating whether a credential is held.</summary>
    internal bool IsHeld => _ends.Length != 0;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var end in _ends)
        {
            end.Dispose();
        }
    }

    /// <summary>Holds the credential that a client uses.</summary>
    /// <param name="certificate">Certificate of the client.</param>
    /// <param name="mode">How the client recognizes revoked certificates, because each way has its own credential.</param>
    /// <returns>The held credential. It is empty on other systems and for a certificate that cannot be used, which the first real connection explains.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<LinkCredential> HoldClientAsync(X509Certificate2 certificate, X509RevocationMode mode) => HoldAsync(
        certificate,
        (pipe, peer, token) => DatabaseLinkTls.ConnectAsync(pipe, PeerName, certificate, [peer], mode, token),
        static (end, peer, token) => end.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = peer, ClientCertificateRequired = true }, token));

    /// <summary>Holds the credential that a server uses.</summary>
    /// <param name="certificate">Certificate of the server.</param>
    /// <returns>The held credential. It is empty on other systems and for a certificate that cannot be used, which the first real connection explains.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<LinkCredential> HoldServerAsync(X509Certificate2 certificate) => HoldAsync(
        certificate,
        (pipe, peer, token) => DatabaseLinkTls.AcceptAsync(pipe, certificate, [peer], X509RevocationMode.NoCheck, token),
        static (end, peer, token) => end.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = PeerName, ClientCertificates = [peer] }, token));

    /// <summary>Connects both ends on Windows.</summary>
    /// <param name="certificate">Certificate whose credential is held.</param>
    /// <param name="hold">Starts the end with the credential.</param>
    /// <param name="answer">Starts the other end.</param>
    /// <returns>The held credential, or an empty one.</returns>
    private static async Task<LinkCredential> HoldAsync(
        X509Certificate2 certificate,
        Func<Stream, X509Certificate2, CancellationToken, Task<SslStream>> hold,
        Func<SslStream, X509Certificate2, CancellationToken, Task> answer)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new();
        }

        using var limit = new CancellationTokenSource(Limit);
        return await ConnectAsync(certificate, hold, answer, limit.Token).ConfigureAwait(false);
    }

    /// <summary>Connects both ends within a time limit.</summary>
    /// <param name="certificate">Certificate whose credential is held.</param>
    /// <param name="hold">Starts the end with the credential.</param>
    /// <param name="answer">Starts the other end.</param>
    /// <param name="cancellationToken">Ends the attempt.</param>
    /// <returns>The held credential, or an empty one.</returns>
    private static async Task<LinkCredential> ConnectAsync(
        X509Certificate2 certificate,
        Func<Stream, X509Certificate2, CancellationToken, Task<SslStream>> hold,
        Func<SslStream, X509Certificate2, CancellationToken, Task> answer,
        CancellationToken cancellationToken)
    {
        NamedPipeServerStream? first = null;
        SslStream? other = null;
        try
        {
            var peer = Peer.Value;
            var expected = certificate.RawData;
            var name = $"reactivedb-{Guid.NewGuid():N}";
            first = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, BufferSize, BufferSize);
            var second = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            other = new(second, false, (_, shown, _, _) => shown is not null && shown.GetRawCertData().AsSpan().SequenceEqual(expected));
            await Task.WhenAll(first.WaitForConnectionAsync(cancellationToken), second.ConnectAsync(cancellationToken)).ConfigureAwait(false);
            var answering = AnswerAsync(other, answer(other, peer, cancellationToken));
            var holder = await hold(first, peer, cancellationToken).ConfigureAwait(false);
            await answering.ConfigureAwait(false);
            return new(holder, other);
        }
        catch (Exception error)
        {
            // The first real connection explains what is wrong with the certificate.
            _ = error;
            if (other is not null)
            {
                await other.DisposeAsync().ConfigureAwait(false);
            }

            if (first is not null)
            {
                await first.DisposeAsync().ConfigureAwait(false);
            }

            return new();
        }
    }

    /// <summary>Closes the other end when it fails, so that the end with the credential does not wait for it.</summary>
    /// <param name="end">Other end.</param>
    /// <param name="answering">Its work.</param>
    /// <returns>Completion of the work.</returns>
    private static async Task AnswerAsync(SslStream end, Task answering)
    {
        try
        {
            await answering.ConfigureAwait(false);
        }
        catch
        {
            await end.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Creates the certificate of the other end. Windows needs a stored key, so it is read again from a file image.</summary>
    /// <returns>The certificate, which only this process trusts and only here.</returns>
    private static X509Certificate2 CreatePeer()
    {
        using var key = RSA.Create(KeySize);
        var request = new CertificateRequest($"CN={PeerName}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new(LinkIssuer.ServerUsage), new(LinkIssuer.ClientUsage)], true));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(PeerName);
        request.CertificateExtensions.Add(names.Build());
        var now = TimeProvider.System.GetUtcNow();
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(LinkIssuer.AuthorityDays));
        return LinkKeyFile.Read(certificate.Export(X509ContentType.Pkcs12), null);
    }
}
