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

Reconnect restores query subscriptions with fresh snapshots. Each command is sent
at most once. An interrupted command may already have committed.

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

## Private certificate authority and client certificate

Programs outside a browser can connect to a host with a private certificate
authority, and prove their own identity with a client certificate:

```csharp
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;

namespace Examples;

public static class PrivateLinkClient
{
    public static Task<DatabaseLinkClient> ConnectAsync(
        X509Certificate2 clientCertificate,
        X509Certificate2Collection serverRoots,
        CancellationToken cancellationToken) =>
        DatabaseLinkClient.ConnectWebSocketAsync(
            new Uri("wss://database.example.internal/db-link"),
            clientCertificate,
            serverRoots,
            cancellationToken);
}
```

These overloads follow the [TLS links](SecureDatabaseLinks.md#security-and-resource-contract).
The host name in the address and the chain of the server are always checked. Null
roots use the platform trust, and revocation is checked online unless another
overload receives a different `X509RevocationMode`. TLS 1.2 is the minimum, and
sessions are not resumed. The server must request the client certificate,
otherwise the client ends the connection before it sends the upgrade. The
overloads accept only `wss` and connect directly without redirects, a proxy, or cookies.

A browser chooses trusted authorities and client certificates itself. There the
overloads throw `PlatformNotSupportedException`. Install the certificates in the
browser or its operating system, and use the overload without certificates.

With TLS 1.3 a server can refuse the client certificate only after the handshake
of the client has ended. The client then sees a closed connection, which counts
as a transport failure and is repeated. Check the log of the host in this case.

## Which failures are repeated

`ReconnectingDatabaseLink` repeats a failed connection with its delay of at most
five seconds in these cases:

- The host cannot be reached, or the connection breaks off.
- The HTTP answer to the upgrade or proxy tunnel is 408, 429, 502, 503 or 504.
  Proxies send these while a host restarts or is overloaded. A `Retry-After`
  header is not used.

Every other HTTP refusal, including redirects and proxy authentication failures,
ends the link. An unverifiable TLS identity also ends the link. Native `wss`
without explicit certificates can use the platform's proxy. Native connections
do not follow redirects.

A browser does not tell a program why an upgrade failed. Lost networks are the
most common reason, so in a browser every failed connection is repeated. A signed-out
user would therefore stay in the state `Reconnecting`. Let the connection
factory ask your host first, for example with an ordinary HTTP request for the
session. Throw an exception such as `UnauthorizedAccessException` when the user has
to sign in again. This ends the link:

```csharp
using System.Net;
using ReactiveDB;

namespace Examples;

public static class BrowserLink
{
    public static ReconnectingDatabaseLink Create(HttpClient http, Uri session, Uri link) => new(async token =>
    {
        using var answer = await http.GetAsync(session, token);
        if (answer.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new UnauthorizedAccessException("Sign in again.");
        }

        return await DatabaseLinkClient.ConnectWebSocketAsync(link, token);
    });
}
```

`HttpClient` reports a lost network as `HttpRequestException`, which would end the
link too. Turn it into an `IOException` if the link should wait for the network.

## Browser runs

The link client runs in Chromium, Firefox and WebKit behind a local reverse proxy
with TLS: query, command, live query, a denied command, and a new connection after
the proxy has cut the old one and answered two upgrades with 503. The host refuses
a page of another origin and a browser without its session cookie before the
upgrade. The page sees only a failed connection in both cases. See
[browser runs](ExtendedPlatforms.md#browser-runs) for versions, results and limits.

The proxy must forward the `Origin` and `Cookie` headers and the upgrade. It should
tell the host that the browser used TLS, for example with `X-Forwarded-Proto`, and
the host must accept this header only from the proxy.

## End of a connection

`DisposeAsync` gives the client two seconds total to wait for an in-progress
write, send its close message, and receive the peer's close. The client aborts
the socket if the handshake cannot finish by the deadline. Concurrent calls to
`DisposeAsync` wait for the same close. A failed frame write ends the connection
and releases the waiting operations. Commands without a valid reply may already
have completed on the host.

## Custom hosts

`DatabaseLinkServer.ServeReactiveWebSocketAsync` serves an accepted socket with your
own callbacks for permission, commands and subscriptions, as `ServeReactiveAsync`
does for a TLS stream. `SyncLinkServer.ServeWebSocketAsync` uses it for the
[paged synchronization](DistributedSync.md#paged-transfer).

## Local development and framing

`wss` is required by default. Local development may explicitly pass
`allowInsecureLoopback: true` to permit `ws` on loopback only. Native `ws`
connects directly without redirects or a proxy. Authentication and grants still
apply. In a browser, the browser controls redirects, routing, and mixed-content
rules.

Binary WebSocket messages carry the existing length-prefixed byte stream. Message
boundaries need not coincide with V1 frames: receivers handle fragmentation and
multiple messages. Text messages and oversized messages fail the session. Existing
V1 frame, operation-name, row, subscription, heartbeat and latest-result mailbox
limits apply unchanged. A new connection sends the V1 `reactivedb.subscribe`
capability request and receives `[0, 1]` before multiplexing operations and watches.
