# Authenticated WebSocket links (V1)

`DatabaseLinkClient.ConnectWebSocketAsync` exposes the existing named operation,
watch and observable APIs to browser/WASM clients through `ClientWebSocket`.
It negotiates the same reactive V1 protocol used by stream links. No SQL or
credentials are accepted in protocol messages.

```csharp
using ReactiveDB;

namespace Examples;

public static class LinkClient
{
    public static async Task WatchAsync(CancellationToken cancellationToken)
    {
        await using var link = new ReconnectingDatabaseLink(
            token => DatabaseLinkClient.ConnectWebSocketAsync(
                new Uri("wss://database.example.com/db-link"), token));
        await foreach (var observation in link.WatchQueryAsync("dashboard", cancellationToken))
        {
            Console.WriteLine("Received a query observation");
        }
    }
}
```

Reconnect restores query subscriptions with fresh snapshots. Commands execute once
and are never replayed: an interrupted command may already have committed.

The HTTP host owns TLS, authentication, authorization policy and the WebSocket
upgrade. Before accepting an upgrade it must require HTTPS, authenticate the
request, validate its browser `Origin` against an explicit allowlist, and enforce
connection limits and deadlines. Use a secure HttpOnly session cookie with an
appropriate SameSite policy for browsers; never put bearer credentials in URLs,
WebSocket subprotocols or operation names. Client URLs reject user information,
queries and fragments. The browser supplies cookies according to its own policies.

Validate the single browser Origin header before accepting the upgrade. The
validator requires an explicit allowlist of complete HTTP(S) origins and matches
the scheme, canonical hostname and effective port. It rejects missing and opaque
origins, credentials, paths, queries and fragments. Invalid allowlist entries fail
as configuration errors. HTTP origins support local development; the production
host must still require HTTPS.

After accepting, pass the same Origin and allowlist with the host's trusted
authenticated `ClaimsPrincipal`:

```csharp
using System.Net.WebSockets;
using System.Security.Claims;
using ReactiveDB;

namespace Examples;

public static class LinkHost
{
    private static readonly Uri[] AllowedOrigins = [new("https://app.example.com")];

    public static void ValidateBeforeUpgrade(string? origin) =>
        DatabaseLinkServer.ValidateWebSocketOrigin(origin, AllowedOrigins);

    public static async Task ServeAcceptedSocketAsync(
        DatabaseLinkServer endpoint,
        WebSocket socket,
        ClaimsPrincipal authenticatedUser,
        string? origin,
        CancellationToken cancellationToken)
    {
        await endpoint.ServeWebSocketAsync(
            socket, authenticatedUser, origin, AllowedOrigins, cancellationToken);
    }
}
```

The Origin-aware overload validates again and disposes a rejected owned socket.
The existing three-argument overload remains available for hosts which enforce
their own Origin policy; it cannot inspect HTTP request headers itself. Native
clients which do not send Origin may use that overload after the host authenticates
them. The Origin-aware overload requires an allowed Origin, including for native
clients; it never treats a missing header as evidence of a trusted caller.

The principal must have an authenticated nonempty name. This method owns and
disposes the accepted socket. The existing `DatabaseLinkServer` authorization
callback receives that name instead of a certificate fingerprint. Register only
fixed trusted SQL operations, grant each identity only its required operations,
and explicitly opt query names into subscriptions. Missing authorization denies
all operations. Grants are checked for each operation and before every snapshot
or update, so revoked access cannot expose later commits. HTTP authentication
expiry and logout should also cancel the connection lifetime.

`wss` is required by default. Local development may explicitly pass
`allowInsecureLoopback: true` to permit `ws` on loopback only; this flag does not
relax authentication or grants. Browser mixed-content rules still apply.

Binary WebSocket messages carry the existing length-prefixed byte stream. Message
boundaries need not coincide with V1 frames: receivers handle fragmentation and
multiple messages. Text messages and oversized messages fail the session. Existing
V1 frame, operation-name, row, subscription, heartbeat and latest-result mailbox
limits apply unchanged. A new connection sends the V1 `reactivedb.subscribe`
capability request and receives `[0, 1]` before multiplexing operations and watches.
