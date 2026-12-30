// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net.WebSockets;
using System.Runtime.ExceptionServices;
using System.Security.Claims;

namespace ReactiveDB;

/// <summary>Hosts reactive V1 behind an HTTP host's authenticated WebSocket upgrade.</summary>
public sealed partial class DatabaseLinkServer
{
    /// <summary>Validates a browser Origin against an explicit HTTP host allowlist before upgrade.</summary>
    /// <param name="origin">The single Origin header value supplied by the browser.</param>
    /// <param name="allowedOrigins">Trusted absolute HTTP or HTTPS origins, without credentials, paths, queries or fragments.</param>
    /// <exception cref="UnauthorizedAccessException">The origin is missing, malformed or not allowed.</exception>
    /// <exception cref="ArgumentException">The allowlist contains an invalid origin.</exception>
    public static void ValidateWebSocketOrigin(string? origin, IReadOnlyCollection<Uri> allowedOrigins)
    {
        ArgumentNullException.ThrowIfNull(allowedOrigins);
        var validOrigin = Uri.TryCreate(origin, UriKind.Absolute, out var requested) && IsWebSocketOrigin(requested);
        var allowed = false;
        foreach (var candidate in allowedOrigins)
        {
            if (candidate is null || !IsWebSocketOrigin(candidate))
            {
                throw new ArgumentException("WebSocket origin allowlist entries must be absolute HTTP or HTTPS origins without credentials, paths, queries or fragments.", nameof(allowedOrigins));
            }

            allowed |= validOrigin && candidate.Scheme == requested!.Scheme
                && string.Equals(candidate.IdnHost, requested.IdnHost, StringComparison.OrdinalIgnoreCase)
                && candidate.Port == requested.Port;
        }

        if (!allowed)
        {
            throw new UnauthorizedAccessException("WebSocket origin is not allowed.");
        }
    }

    /// <summary>Serves reactive V1 for a custom host on an owned WebSocket of an already authenticated HTTP principal.</summary>
    /// <param name="socket">Open owned WebSocket accepted by the HTTP host.</param>
    /// <param name="principal">Trusted authenticated HTTP identity, never supplied by a wire message.</param>
    /// <param name="authorize">Checks the principal name, the operation and whether it is a subscription.</param>
    /// <param name="execute">Executes an authorized operation.</param>
    /// <param name="watch">Provides committed snapshots for an authorized query.</param>
    /// <param name="cancellationToken">Session lifetime.</param>
    /// <returns>Session completion.</returns>
    /// <exception cref="UnauthorizedAccessException">The principal lacks an authenticated name.</exception>
    /// <exception cref="InvalidOperationException">The socket is not open.</exception>
    /// <exception cref="InvalidDataException">The peer does not negotiate reactive V1.</exception>
    /// <exception cref="TaskCanceledException">The host canceled the negotiated session.</exception>
    /// <remarks>The host must require HTTPS, validate browser Origin with <see cref="ValidateWebSocketOrigin"/> and authenticate before it accepts the upgrade.</remarks>
    public static async Task ServeReactiveWebSocketAsync(
        WebSocket socket,
        ClaimsPrincipal principal,
        Func<string, string, bool, CancellationToken, ValueTask<bool>> authorize,
        Func<string, CancellationToken, Task<byte[]>> execute,
        Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> watch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(socket);
        var stream = new DatabaseLinkWebSocketStream(socket);
        try
        {
            ArgumentNullException.ThrowIfNull(principal);
            ArgumentNullException.ThrowIfNull(authorize);
            ArgumentNullException.ThrowIfNull(execute);
            ArgumentNullException.ThrowIfNull(watch);
            var identity = principal.Identity;
            if (identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(identity.Name))
            {
                throw new UnauthorizedAccessException("WebSocket links require an authenticated named principal.");
            }

            if (socket.State != WebSocketState.Open)
            {
                throw new InvalidOperationException("WebSocket link must be open.");
            }

            var request = await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumRequestLength, cancellationToken).ConfigureAwait(false);
            if (!request.AsSpan().SequenceEqual(DatabaseLinkFrame.Request("reactivedb.subscribe")))
            {
                throw new InvalidDataException("WebSocket link requires reactive V1 negotiation.");
            }

            var session = DatabaseLinkSession.ServeAsync(
                stream,
                (name, observing, token) => authorize(identity.Name, name, observing, token),
                execute,
                watch,
                cancellationToken);
            await session.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (session.Exception is { } errors)
            {
                var error = errors.InnerExceptions[0];
                if (error is not EndOfStreamException || socket.CloseStatus != WebSocketCloseStatus.NormalClosure)
                {
                    ExceptionDispatchInfo.Throw(error);
                }
            }

            if (session.IsCanceled)
            {
                throw new TaskCanceledException(session);
            }
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Serves an owned authenticated socket after enforcing the browser Origin allowlist.</summary>
    /// <param name="socket">Open owned WebSocket accepted by the HTTP host.</param>
    /// <param name="principal">Trusted authenticated HTTP identity.</param>
    /// <param name="origin">The single browser Origin header value.</param>
    /// <param name="allowedOrigins">Trusted HTTP or HTTPS origins permitted by the host.</param>
    /// <param name="cancellationToken">Session lifetime.</param>
    /// <returns>Session completion.</returns>
    /// <remarks>Also call <see cref="ValidateWebSocketOrigin"/> before accepting the HTTP upgrade. TLS and HTTP authentication remain host responsibilities.</remarks>
    public async Task ServeWebSocketAsync(WebSocket socket, ClaimsPrincipal principal, string? origin, IReadOnlyCollection<Uri> allowedOrigins, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(socket);
        try
        {
            ValidateWebSocketOrigin(origin, allowedOrigins);
        }
        catch
        {
            socket.Abort();
            socket.Dispose();
            throw;
        }

        await ServeWebSocketAsync(socket, principal, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Serves an owned WebSocket for an already authenticated HTTP principal.</summary>
    /// <param name="socket">Open owned WebSocket accepted by the HTTP host.</param>
    /// <param name="principal">Trusted authenticated HTTP identity, never supplied by a wire message.</param>
    /// <param name="cancellationToken">Session lifetime.</param>
    /// <returns>Session completion.</returns>
    /// <exception cref="UnauthorizedAccessException">The principal lacks an authenticated name.</exception>
    /// <exception cref="InvalidOperationException">The socket is not open.</exception>
    /// <exception cref="InvalidDataException">The peer does not negotiate reactive V1.</exception>
    /// <exception cref="TaskCanceledException">The host canceled the negotiated session.</exception>
    /// <remarks>
    /// The host must require HTTPS, validate browser Origin, authenticate before accepting the upgrade and pass its trusted principal.
    /// The existing authorization callback receives the principal name on each operation and update.
    /// </remarks>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ServeWebSocketAsync(WebSocket socket, ClaimsPrincipal principal, CancellationToken cancellationToken) => ServeReactiveWebSocketAsync(
        socket,
        principal,
        (identity, name, observing, token) => _authorize is null ? ValueTask.FromResult(false) : AuthorizeAsync(identity, name, observing, token),
        ExecuteAsync,
        (name, token) => _manager.WatchAsync(name, ct => ObserveAsync(name, ct), token),
        cancellationToken);

    /// <summary>Checks that a URI describes only a browser HTTP origin.</summary>
    /// <param name="origin">Origin to inspect.</param>
    /// <returns>Whether the URI has the permitted shape.</returns>
    private static bool IsWebSocketOrigin(Uri origin)
    {
        if (!origin.IsAbsoluteUri || origin.Scheme is not ("http" or "https")
            || origin.UserInfo.Length != 0 || origin.AbsolutePath != "/"
            || origin.Query.Length != 0 || origin.Fragment.Length != 0)
        {
            return false;
        }

        return HasOriginOnlyText(origin.OriginalString);
    }

    /// <summary>Rejects paths and whitespace that URI parsing would otherwise normalize away.</summary>
    /// <param name="text">Original URI text.</param>
    /// <returns>Whether the text contains only an origin and optional root slash.</returns>
    private static bool HasOriginOnlyText(string text)
    {
        const string schemeSeparator = "://";
        var original = text.AsSpan();
        var authority = original[(original.IndexOf(schemeSeparator, StringComparison.Ordinal) + schemeSeparator.Length)..];
        var separator = authority.IndexOfAny('/', '\\');
        return original.Trim().Length == original.Length
            && (separator < 0 || (separator == authority.Length - 1 && authority[separator] == '/'));
    }
}
