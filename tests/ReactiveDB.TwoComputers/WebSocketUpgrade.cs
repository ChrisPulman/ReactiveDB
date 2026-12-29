// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.WebSockets;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace ReactiveDB.TwoComputers;

/// <summary>The smallest HTTPS host for one WebSocket: mutual TLS and one HTTP/1.1 upgrade on an accepted connection.</summary>
internal static class WebSocketUpgrade
{
    /// <summary>Largest accepted request header.</summary>
    private const int MaximumHeader = 8192;

    /// <summary>Header with the random key of the client.</summary>
    private const string KeyHeader = "Sec-WebSocket-Key:";

    /// <summary>Protocol constant of RFC 6455.</summary>
    private const string ProtocolKey = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    /// <summary>Authenticates a client by its certificate and accepts its upgrade.</summary>
    /// <param name="transport">Accepted connection, owned by the returned socket.</param>
    /// <param name="certificate">Server certificate with private key.</param>
    /// <param name="trustedRoots">Issuers of accepted clients.</param>
    /// <param name="revocationMode">Certificate revocation policy.</param>
    /// <param name="cancellationToken">Handshake deadline.</param>
    /// <returns>The open socket, the principal, and the remote certificate to dispose after the socket.</returns>
    /// <exception cref="InvalidDataException">The authenticated stream did not supply a client certificate.</exception>
    internal static async Task<(WebSocket Socket, ClaimsPrincipal Principal, X509Certificate Peer)> AcceptAsync(
        Stream transport,
        X509Certificate2 certificate,
        X509Certificate2Collection trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken)
    {
        var stream = await DatabaseLinkTls.AcceptAsync(transport, certificate, trustedRoots, revocationMode, cancellationToken);
        X509Certificate? peer = null;
        try
        {
            peer = stream.RemoteCertificate ?? throw new InvalidDataException("The authenticated connection has no client certificate.");
            var key = await ReadKeyAsync(stream, cancellationToken);
            var proof = Convert.ToBase64String(CryptographicOperations.HashData(HashAlgorithmName.SHA1, Encoding.ASCII.GetBytes(key + ProtocolKey)));
            var answer = $"HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Accept: {proof}\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(answer), cancellationToken);
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, peer.GetCertHashString(HashAlgorithmName.SHA256))], "certificate");
            return (WebSocket.CreateFromStream(stream, true, null, Timeout.InfiniteTimeSpan), new(identity), peer);
        }
        catch
        {
            await DisposeFailedUpgradeAsync(stream, peer);
            throw;
        }
    }

    /// <summary>Disposes the TLS stream before its original remote certificate.</summary>
    /// <param name="stream">The failed upgrade's stream.</param>
    /// <param name="peer">The remote certificate if available.</param>
    /// <returns>Completion of disposal.</returns>
    private static async ValueTask DisposeFailedUpgradeAsync(Stream stream, X509Certificate? peer)
    {
        try
        {
            await stream.DisposeAsync();
        }
        finally
        {
            peer?.Dispose();
        }
    }

    /// <summary>Reads one HTTP request without a body.</summary>
    /// <param name="stream">Authenticated stream.</param>
    /// <param name="cancellationToken">Handshake deadline.</param>
    /// <returns>The key of the client.</returns>
    /// <exception cref="InvalidDataException">The request is no WebSocket upgrade.</exception>
    private static async Task<string> ReadKeyAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[MaximumHeader];
        var length = 0;
        while (!header.AsSpan(0, length).EndsWith("\r\n\r\n"u8))
        {
            // The first WebSocket frame can follow at once, so nothing behind the header may be read here.
            await stream.ReadExactlyAsync(header.AsMemory(length, 1), cancellationToken);
            length++;
        }

        foreach (var line in Encoding.ASCII.GetString(header, 0, length).Split("\r\n"))
        {
            if (line.StartsWith(KeyHeader, StringComparison.OrdinalIgnoreCase))
            {
                return line[KeyHeader.Length..].Trim();
            }
        }

        throw new InvalidDataException("The request is not a WebSocket upgrade.");
    }
}
