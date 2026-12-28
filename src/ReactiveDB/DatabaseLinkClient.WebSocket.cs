// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.WebSockets;
using System.Security.Authentication;

namespace ReactiveDB;

/// <summary>Browser-compatible reactive V1 connections over authenticated WebSockets.</summary>
public sealed partial class DatabaseLinkClient
{
    /// <summary>Connects a secure browser-compatible reactive V1 WebSocket.</summary>
    /// <param name="endpoint">Secure endpoint without URL credentials.</param>
    /// <param name="cancellationToken">Connection and negotiation deadline.</param>
    /// <returns>An owned reactive client.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<DatabaseLinkClient> ConnectWebSocketAsync(Uri endpoint, CancellationToken cancellationToken) =>
        ConnectWebSocketAsync(endpoint, false, cancellationToken);

    /// <summary>Connects using browser-compatible WebSockets and negotiates reactive V1.</summary>
    /// <param name="endpoint">Secure WebSocket endpoint; credentials must not be placed in its URL.</param>
    /// <param name="allowInsecureLoopback">Explicit development-only permission for ws on loopback.</param>
    /// <param name="cancellationToken">Connection and negotiation deadline.</param>
    /// <returns>An owned client supporting operations, watches and reconnect supervision.</returns>
    /// <exception cref="ArgumentException">The endpoint is insecure or contains credentials.</exception>
    /// <exception cref="IOException">The WebSocket transport cannot connect or ends during negotiation.</exception>
    /// <remarks>The HTTP host authenticates the upgrade, typically using a secure session cookie. Browser clients use the browser's cookie and TLS policies.</remarks>
    public static async Task<DatabaseLinkClient> ConnectWebSocketAsync(Uri endpoint, bool allowInsecureLoopback, CancellationToken cancellationToken)
    {
        ValidateWebSocketEndpoint(endpoint, allowInsecureLoopback);
        var socket = new ClientWebSocket();
        try
        {
            await socket.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
            return await OpenReactiveAsync(new DatabaseLinkWebSocketStream(socket), cancellationToken).ConfigureAwait(false);
        }
        catch (WebSocketException error) when (IsWebSocketTransportFailure(error))
        {
            socket.Dispose();
            throw new IOException("The database link WebSocket connection failed.", error);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Identifies network failures while preserving TLS identity and HTTP upgrade rejection.</summary>
    /// <param name="error">Connection failure supplied by the WebSocket implementation.</param>
    /// <returns>Whether the connection supervisor may retry the transport.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsWebSocketTransportFailure(WebSocketException error) => error.InnerException is HttpRequestException
    {
        HttpRequestError: not HttpRequestError.SecureConnectionError,
        InnerException: not AuthenticationException,
    };

    /// <summary>Validates the endpoint before creating a network connection.</summary>
    /// <param name="endpoint">Requested endpoint.</param>
    /// <param name="allowInsecureLoopback">Development-only loopback permission.</param>
    /// <exception cref="ArgumentException">Endpoint violates the transport policy.</exception>
    internal static void ValidateWebSocketEndpoint(Uri endpoint, bool allowInsecureLoopback)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!endpoint.IsAbsoluteUri
            || (endpoint.Scheme != "wss" && !(allowInsecureLoopback && endpoint.Scheme == "ws" && endpoint.IsLoopback))
            || endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
        {
            throw new ArgumentException("WebSocket links require wss without URL credentials, query or fragment; ws loopback requires explicit development permission.", nameof(endpoint));
        }
    }
}
