// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB;

/// <summary>Browser-compatible reactive V1 connections over authenticated WebSockets.</summary>
public sealed partial class DatabaseLinkClient
{
    /// <summary>No visible HTTP or network cause.</summary>
    private const byte WebSocketFailureUnknown = 0;

    /// <summary>A transport failure for which reconnecting may succeed.</summary>
    private const byte WebSocketFailureTransient = 1;

    /// <summary>An authentication, refusal or uninspectable failure.</summary>
    private const byte WebSocketFailureFinal = 2;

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
    /// <exception cref="IOException">The WebSocket transport cannot connect now, a proxy or host is temporarily unavailable, or the connection ends during negotiation.</exception>
    /// <exception cref="WebSocketException">The host refused the upgrade, or its TLS identity could not be verified.</exception>
    /// <remarks>The HTTP host authenticates the upgrade, typically using a secure session cookie. Browser clients use the browser's cookie and TLS policies.</remarks>
    public static async Task<DatabaseLinkClient> ConnectWebSocketAsync(Uri endpoint, bool allowInsecureLoopback, CancellationToken cancellationToken)
    {
        ValidateWebSocketEndpoint(endpoint, allowInsecureLoopback);
        return await UpgradeAsync(endpoint, null, OperatingSystem.IsBrowser(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Connects a mutually authenticated reactive V1 WebSocket using online revocation checks.</summary>
    /// <param name="endpoint">Secure wss endpoint without URL credentials. Its host is the expected server name.</param>
    /// <param name="certificate">Client certificate with private key.</param>
    /// <param name="trustedRoots">Private PKI roots; null uses platform trust.</param>
    /// <param name="cancellationToken">Connection and negotiation deadline.</param>
    /// <returns>An owned reactive client.</returns>
    /// <exception cref="PlatformNotSupportedException">The client runs in a browser, which selects trust and client certificates itself.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<DatabaseLinkClient> ConnectWebSocketAsync(
        Uri endpoint,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        CancellationToken cancellationToken) =>
        ConnectWebSocketAsync(endpoint, certificate, trustedRoots, X509RevocationMode.Online, cancellationToken);

    /// <summary>Connects a mutually authenticated reactive V1 WebSocket, also to a host with a private certificate authority.</summary>
    /// <param name="endpoint">Secure wss endpoint without URL credentials. Its host is the expected server name.</param>
    /// <param name="certificate">Client certificate with private key.</param>
    /// <param name="trustedRoots">Private PKI roots; null uses platform trust.</param>
    /// <param name="revocationMode">Certificate revocation policy. NoCheck requires an explicit private PKI policy decision.</param>
    /// <param name="cancellationToken">Connection and negotiation deadline.</param>
    /// <returns>An owned reactive client.</returns>
    /// <exception cref="ArgumentException">The endpoint is not a plain wss address, or the certificate has no private key.</exception>
    /// <exception cref="IOException">The WebSocket transport cannot connect now, a proxy or host is temporarily unavailable, or the connection ends during negotiation.</exception>
    /// <exception cref="PlatformNotSupportedException">The client runs in a browser, which selects trust and client certificates itself.</exception>
    /// <exception cref="WebSocketException">The host refused the upgrade, its TLS identity could not be verified, or it did not ask for the client certificate.</exception>
    /// <remarks>The name and the chain of the server certificate are always checked, and the host must request the client certificate.</remarks>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task<DatabaseLinkClient> ConnectWebSocketAsync(
        Uri endpoint,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken) =>
        ConnectWebSocketAsync(endpoint, certificate, trustedRoots, revocationMode, OperatingSystem.IsBrowser(), cancellationToken);

    /// <summary>Connects a mutually authenticated WebSocket unless the client runs in a browser.</summary>
    /// <param name="endpoint">Secure wss endpoint.</param>
    /// <param name="certificate">Client certificate with private key.</param>
    /// <param name="trustedRoots">Private PKI roots; null uses platform trust.</param>
    /// <param name="revocationMode">Certificate revocation policy.</param>
    /// <param name="isBrowser">Whether a browser owns TLS.</param>
    /// <param name="cancellationToken">Connection and negotiation deadline.</param>
    /// <returns>An owned reactive client.</returns>
    /// <exception cref="PlatformNotSupportedException">The client runs in a browser.</exception>
    internal static async Task<DatabaseLinkClient> ConnectWebSocketAsync(
        Uri endpoint,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        bool isBrowser,
        CancellationToken cancellationToken)
    {
        ValidateWebSocketEndpoint(endpoint, false);
        if (isBrowser)
        {
            throw new PlatformNotSupportedException(
                "A browser selects trusted authorities and client certificates itself. Install them in the browser or its system, and connect without certificate arguments.");
        }

        return await UpgradeAsync(endpoint, DatabaseLinkTls.ClientOptions(certificate, trustedRoots, revocationMode), false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Decides whether the connection supervisor may repeat a failed upgrade.</summary>
    /// <param name="error">Connection failure supplied by the WebSocket implementation.</param>
    /// <param name="status">HTTP answer to the upgrade, or zero without one.</param>
    /// <param name="isBrowser">Whether a browser made the connection. It hides the reason of every failure.</param>
    /// <returns>True for network failures and temporary HTTP answers. TLS identity failures and other HTTP answers are final when they are visible.</returns>
    internal static bool IsWebSocketTransportFailure(WebSocketException error, HttpStatusCode status, bool isBrowser)
    {
        if (isBrowser)
        {
            return true;
        }

        var failure = ClassifyWebSocketExceptionChain(error);
        return failure != WebSocketFailureFinal
            && (status != 0 ? IsTemporaryWebSocketStatus(status) : failure == WebSocketFailureTransient);
    }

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

    /// <summary>Upgrades one HTTP connection and negotiates reactive V1.</summary>
    /// <param name="endpoint">Validated endpoint.</param>
    /// <param name="security">Client identity and trust, or null for the settings of the platform.</param>
    /// <param name="isBrowser">Whether a browser makes the connection.</param>
    /// <param name="cancellationToken">Connection and negotiation deadline.</param>
    /// <returns>An owned reactive client.</returns>
    /// <exception cref="IOException">The failure can be temporary.</exception>
    internal static async Task<DatabaseLinkClient> UpgradeAsync(Uri endpoint, SslClientAuthenticationOptions? security, bool isBrowser, CancellationToken cancellationToken)
    {
        var socket = new ClientWebSocket();
        var identity = new WebSocketTlsIdentity();
        try
        {
            if (!isBrowser)
            {
                // A browser reveals no HTTP answer and refuses to change this setting, whatever its value is.
                socket.Options.CollectHttpResponseDetails = true;
            }

            var opening = isBrowser
                ? socket.ConnectAsync(endpoint, cancellationToken)
                : OpenSocketAsync(socket, endpoint, security, identity, cancellationToken);
            await opening.ConfigureAwait(false);
        }
        catch (WebSocketException error) when (IsWebSocketTransportFailure(error, isBrowser ? default : socket.HttpStatusCode, isBrowser))
        {
            socket.Dispose();
            identity.Dispose();
            throw new IOException("The database link WebSocket connection failed.", error);
        }
        catch
        {
            socket.Dispose();
            identity.Dispose();
            throw;
        }

        return await OpenReactiveAsync(new DatabaseLinkWebSocketStream(socket, identity), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Requires the TLS session that authenticated the HTTP connection.</summary>
    /// <param name="stream">Session captured during TLS validation.</param>
    /// <returns>The captured session.</returns>
    /// <exception cref="AuthenticationException">The TLS session is unavailable.</exception>
    internal static SslStream RequireWebSocketTlsSession(SslStream? stream) =>
        stream ?? throw new AuthenticationException("The TLS session is unavailable.");

    /// <summary>Classifies bounded nested HTTP and authentication failures.</summary>
    /// <param name="error">Upgrade exception.</param>
    /// <returns>The strongest visible failure classification.</returns>
    private static byte ClassifyWebSocketExceptionChain(Exception error)
    {
        var result = WebSocketFailureUnknown;
        const int maximumDepth = 32;
        var current = (Exception?)error;
        for (var depth = 0; current is not null && depth < maximumDepth; depth++, current = current.InnerException)
        {
            var failure = ClassifyWebSocketException(current);
            if (failure == WebSocketFailureFinal)
            {
                return failure;
            }

            if (failure == WebSocketFailureTransient)
            {
                result = failure;
            }
        }

        return current is null ? result : WebSocketFailureFinal;
    }

    /// <summary>Classifies one visible transport failure.</summary>
    /// <param name="error">One exception in the chain.</param>
    /// <returns>Its failure classification.</returns>
    private static byte ClassifyWebSocketException(Exception error) => error switch
    {
        AuthenticationException or HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } => WebSocketFailureFinal,
        HttpRequestException { StatusCode: { } status } => IsTemporaryWebSocketStatus(status) ? WebSocketFailureTransient : WebSocketFailureFinal,
        HttpRequestException => WebSocketFailureTransient,
        _ => WebSocketFailureUnknown,
    };

    /// <summary>Recognizes HTTP responses for which reconnecting may succeed.</summary>
    /// <param name="status">Upgrade or proxy response.</param>
    /// <returns>Whether the response is temporary.</returns>
    private static bool IsTemporaryWebSocketStatus(HttpStatusCode status) => status is
        HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway
        or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    /// <summary>Opens the HTTP connection, with a transport of its own when it has its own identity and trust.</summary>
    /// <param name="socket">New socket.</param>
    /// <param name="endpoint">Validated endpoint.</param>
    /// <param name="security">Client identity and trust, or null for the settings of the platform.</param>
    /// <param name="identity">Owns any exposed peer certificate.</param>
    /// <param name="cancellationToken">Connection deadline.</param>
    /// <returns>Completion of the upgrade.</returns>
    private static async Task OpenSocketAsync(
        ClientWebSocket socket,
        Uri endpoint,
        SslClientAuthenticationOptions? security,
        WebSocketTlsIdentity identity,
        CancellationToken cancellationToken)
    {
        using var invoker = new HttpMessageInvoker(CreateHandler(security, endpoint.Scheme == "wss", identity));
        await socket.ConnectAsync(endpoint, invoker, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates the HTTP transport of one connection with its own identity and trust.</summary>
    /// <param name="security">Strict client settings, or platform policy.</param>
    /// <param name="isSecure">Whether the endpoint uses TLS.</param>
    /// <param name="identity">Owns any exposed peer certificate.</param>
    /// <returns>A transport that follows no redirects and keeps no cookies.</returns>
    private static SocketsHttpHandler CreateHandler(SslClientAuthenticationOptions? security, bool isSecure, WebSocketTlsIdentity identity)
    {
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = security is null && isSecure, UseCookies = false, PooledConnectionLifetime = TimeSpan.Zero };
        if (security is not null)
        {
            SslStream? authenticatedStream = null;
            security.RemoteCertificateValidationCallback = (sender, _, _, errors) =>
            {
                authenticatedStream = sender as SslStream;
                return errors == SslPolicyErrors.None;
            };
            handler.SslOptions = security;
            handler.PlaintextStreamFilter = (context, _) =>
            {
                // The HTTP stack may wrap its plaintext stream. The validation callback identifies the actual TLS session.
                var stream = RequireWebSocketTlsSession(authenticatedStream);

                try
                {
                    DatabaseLinkTls.CheckSession(stream);
                }
                finally
                {
                    identity.Certificate = stream.RemoteCertificate;
                }

                return ValueTask.FromResult(context.PlaintextStream);
            };
        }

        return handler;
    }

    /// <summary>Owns the peer certificate exposed while checking a client TLS session.</summary>
    private sealed class WebSocketTlsIdentity : IDisposable
    {
        /// <summary>Gets or sets the certificate retained through transport shutdown.</summary>
        internal X509Certificate? Certificate { get; set; }

        /// <inheritdoc/>
        public void Dispose()
        {
            Certificate?.Dispose();
            Certificate = null;
        }
    }
}
