// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace ReactiveDB.TwoComputers;

/// <summary>Exchanges bounded test coordination and evidence messages over an authenticated TCP session.</summary>
/// <param name="tcp">Owned connected socket.</param>
/// <param name="stream">Owned authenticated TLS stream.</param>
internal sealed class ControlChannel(TcpClient tcp, SslStream stream) : IAsyncDisposable
{
    /// <summary>Maximum JSON body size for a single coordination message.</summary>
    private const int MaximumMessageSize = 16 * 1024 * 1024;

    /// <summary>Gets the local control connection address and port.</summary>
    public string LocalAddress => tcp.Client.LocalEndPoint?.ToString() ?? string.Empty;

    /// <summary>Gets the remote control connection address and port.</summary>
    public string RemoteAddress => tcp.Client.RemoteEndPoint?.ToString() ?? string.Empty;

    /// <summary>Gets the local address of the authenticated route, as IPv4 where the route uses IPv4.</summary>
    public IPAddress LocalIpAddress
    {
        get
        {
            var address = ((IPEndPoint)tcp.Client.LocalEndPoint!).Address;
            return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        }
    }

    /// <summary>Gets the address used for the authenticated route, independent of DNS address order.</summary>
    public IPAddress RemoteIpAddress => ((IPEndPoint)tcp.Client.RemoteEndPoint!).Address;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            tcp.Dispose();
        }
    }

    /// <summary>Accepts a mutual TLS connection from the pinned client identity.</summary>
    /// <param name="listener">TCP listener for the case.</param>
    /// <param name="local">Local TLS identities.</param>
    /// <param name="peer">Trusted peer certificates.</param>
    /// <param name="token">Operation deadline and cancellation.</param>
    /// <returns>The authenticated host channel.</returns>
    internal static async Task<ControlChannel> AcceptAsync(TcpListener listener, Certificates local, Certificates peer, CancellationToken token)
    {
        var socket = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
        var tls = OpenStream(socket, peer.Client);

        try
        {
            var options = new SslServerAuthenticationOptions
            {
                ServerCertificate = local.Server,
                ClientCertificateRequired = true,
                CertificateChainPolicy = CreatePolicy(peer.Client, "1.3.6.1.5.5.7.3.2", local.RevocationMode),
                AllowTlsResume = false,
            };
            await tls.AuthenticateAsServerAsync(options, token).ConfigureAwait(false);
            ValidateSession(tls);
            return new(socket, tls);
        }
        catch
        {
            await tls.DisposeAsync().ConfigureAwait(false);
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Connects with mutual TLS and validates the requested DNS name and pinned server identity.</summary>
    /// <param name="host">Host participant.</param>
    /// <param name="port">Listener port.</param>
    /// <param name="local">Local TLS identities.</param>
    /// <param name="peer">Trusted peer certificates.</param>
    /// <param name="token">Operation deadline and cancellation.</param>
    /// <returns>The authenticated checker channel.</returns>
    internal static async Task<ControlChannel> ConnectAsync(string host, int port, Certificates local, Certificates peer, CancellationToken token)
    {
        var socket = new TcpClient();

        try
        {
            await socket.ConnectAsync(host, port, token).ConfigureAwait(false);
            var tls = OpenStream(socket, peer.Server);

            try
            {
                var options = new SslClientAuthenticationOptions
                {
                    TargetHost = host,
                    ClientCertificates = [local.Client],
                    CertificateChainPolicy = CreatePolicy(peer.Server, "1.3.6.1.5.5.7.3.1", local.RevocationMode),
                    AllowTlsResume = false,
                };
                await tls.AuthenticateAsClientAsync(options, token).ConfigureAwait(false);
                ValidateSession(tls);
                return new(socket, tls);
            }
            catch
            {
                await tls.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Sends one JSON coordination message.</summary>
    /// <typeparam name="T">The message type agreed by both participants.</typeparam>
    /// <param name="value">Value being processed.</param>
    /// <param name="token">Operation deadline and cancellation.</param>
    /// <returns>A task that completes after writing the message.</returns>
    internal async Task SendAsync<T>(T value, CancellationToken token)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(value, ControlJson.Message<T>());
        ValidateSize(body.Length);
        var header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(header, body.Length);
        await stream.WriteAsync(header, token).ConfigureAwait(false);
        await stream.WriteAsync(body, token).ConfigureAwait(false);
    }

    /// <summary>Reads the next complete JSON coordination message.</summary>
    /// <typeparam name="T">The expected message type.</typeparam>
    /// <param name="token">Operation deadline and cancellation.</param>
    /// <returns>The decoded message.</returns>
    /// <exception cref="InvalidDataException">The message is null.</exception>
    internal async Task<T> ReceiveAsync<T>(CancellationToken token)
    {
        var header = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        ValidateSize(length);
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize(body, ControlJson.Message<T>()) ?? throw new InvalidDataException("Empty coordination message.");
    }

    /// <summary>Configures ordinary TLS validation with an additional exact peer-certificate pin.</summary>
    /// <param name="socket">Connected TCP client.</param>
    /// <param name="expected">Pinned remote certificate.</param>
    /// <returns>The configured TLS stream.</returns>
    private static SslStream OpenStream(TcpClient socket, X509Certificate2 expected)
    {
        socket.NoDelay = true;
        var fingerprint = expected.GetCertHash(HashAlgorithmName.SHA256);
        return new(socket.GetStream(), false, (_, certificate, _, errors) =>
            errors == SslPolicyErrors.None && certificate is not null
            && CryptographicOperations.FixedTimeEquals(certificate.GetCertHash(HashAlgorithmName.SHA256), fingerprint));
    }

    /// <summary>Creates the trust policy for the supplied peer and laboratory revocation setting.</summary>
    /// <param name="trustedPeer">Trusted peer certificate.</param>
    /// <param name="purpose">TLS authentication usage.</param>
    /// <param name="revocation">Revocation policy for this PKI.</param>
    /// <returns>The certificate chain policy.</returns>
    private static X509ChainPolicy CreatePolicy(X509Certificate2 trustedPeer, string purpose, X509RevocationMode revocation) => new()
    {
        TrustMode = X509ChainTrustMode.CustomRootTrust,
        CustomTrustStore = { trustedPeer },
        ApplicationPolicy = { new Oid(purpose) },
        DisableCertificateDownloads = true,
        RevocationMode = revocation,
    };

    /// <summary>Requires an authenticated, signed and encrypted TLS session.</summary>
    /// <param name="tls">Negotiated TLS stream.</param>
    /// <exception cref="AuthenticationException">The session is not signed, encrypted and mutually authenticated.</exception>
    private static void ValidateSession(SslStream tls)
    {
        if (!tls.IsMutuallyAuthenticated || !tls.IsEncrypted || !tls.IsSigned)
        {
            throw new AuthenticationException("The control connection requires signed and encrypted mutual TLS.");
        }
    }

    /// <summary>Rejects messages outside the agreed frame length range.</summary>
    /// <param name="length">Message size in bytes.</param>
    /// <exception cref="InvalidDataException">The message size falls outside the allowed range.</exception>
    private static void ValidateSize(int length)
    {
        if (length is <= 0 or > MaximumMessageSize)
        {
            throw new InvalidDataException($"Invalid coordination message length {length}.");
        }
    }
}
