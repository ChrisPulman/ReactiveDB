# Reactive queries over a ReactiveDB database link

Use a reactive session when a screen should update after another application commits a change. The host watches its own database. Clients receive complete query results on the existing mutual TLS connection. A quiet database needs no refresh queries.

[![Two clients subscribe to a shared query on the LAN.](diagrams/lan-subscriptions.svg)](diagrams/lan-subscriptions.svg)

See the [factory flow diagrams](FactoryFlows.md) for examples of two operators sharing a line, a dashboard observing both factories and a service applying configuration updates.

The [three-computer sample](FactorySites.md) includes a listener, reconnecting clients, certificate setup and per-site query grants.

## Publish a query

Start with the [certificate and transport setup](SecureDatabaseLinks.md#hosting-and-calling). Assume the host owns an open `Database` or `DatabaseFile` named `database` with an `orders` table. Create one endpoint for the database and reuse it across accepted connections.

<!-- Compiled with the examples, not shown.
```csharp example: publish-query
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;

Stream stream = Stream.Null;
X509Certificate2 serverCertificate = null!;
X509Certificate2Collection? clientRoots = null;
CancellationToken sessionToken = default;
var (dashboardFingerprint, dispatchFingerprint) = ("A", "B");
var database = new Database();
```
-->

```csharp continue: publish-query
var server = new DatabaseLinkServer(
    database,
    new Dictionary<string, string>
    {
        ["orders.open"] = "SELECT id FROM orders WHERE shipped = false"
    },
    new Dictionary<string, string>
    {
        ["orders.ship42"] =
            "UPDATE orders SET shipped = true WHERE id = 42"
    },
    (fingerprint, name, token) => ValueTask.FromResult(
        string.Equals(fingerprint, dashboardFingerprint, StringComparison.Ordinal)
            && name == "orders.open"
        || string.Equals(fingerprint, dispatchFingerprint, StringComparison.Ordinal)
            && name is "orders.open" or "orders.ship42"),
    subscriptions: ["orders.open"]);

// Run once for each accepted connection, with its own session lifetime.
await server.ServeAsync(stream, serverCertificate, clientRoots, sessionToken);
```

Only registered queries in `subscriptions` are observable. The example grants a dashboard read access and a dispatcher permission to ship a specific order. Use a thread-safe authorization callback. The server checks permission when a watch starts and directly before it writes each observation. An observation that had to wait behind other data is checked again after the wait, so a grant that you withdraw before the callback reads it also stops it. The callback can take its time: after 100 milliseconds the other answers of the session pass it. An answer that other messages have overtaken does not count: the server asks again and holds the other answers twice as long, up to 3.2 seconds. Close sessions if access must end while a command runs. Keep the registered SQL and credentials on the host.

## Read and write over one connection

The client supplies a connected duplex stream and the server name expected by its certificate. Use `ConnectReactiveAsync` to select reactive mode. The regular `ConnectAsync` API supports sequential requests. Status 0 returns the result. Status 1 reports denial and closes the sequential connection. Any other status closes the connection and leaves the operation outcome unknown.

<!-- Compiled with the examples, not shown.
```csharp example: watch-query
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;

Stream stream = Stream.Null;
var serverName = "db.example.internal";
X509Certificate2 clientCertificate = null!;
X509Certificate2Collection? serverRoots = null;
CancellationToken stop = default;
CancellationToken connectToken = default;
```
-->

```csharp continue: watch-query
await using var link = await DatabaseLinkClient.ConnectReactiveAsync(
    stream, serverName, clientCertificate, serverRoots, connectToken);

await using var orders = link.WatchQueryAsync("orders.open", stop)
    .GetAsyncEnumerator(stop);

if (await orders.MoveNextAsync())
{
    Console.WriteLine($"Initial version {orders.Current.Version}");
}

// This example runs on the dispatcher's connection.
byte[] count = await link.ExecuteAsync("orders.ship42", stop);
Console.WriteLine(System.Text.Encoding.UTF8.GetString(count));

while (await orders.MoveNextAsync())
{
    Console.WriteLine($"Version {orders.Current.Version}: {orders.Current.Rows.Length} open");
}
```

An authorized dashboard can subscribe independently on another machine. For observable consumers, use `link.ObserveQuery("orders.open", stop)` and dispose the subscription when the view closes. Each subscription starts its own watch. A command reply and the snapshot it caused may arrive in either order. No update is promised for a command that changes nothing.

## Recover after a network outage

[![A reconnecting client opens a new authenticated session and receives current snapshots.](diagrams/internet-reconnect.svg)](diagrams/internet-reconnect.svg)

Supply a factory that creates a **fresh** transport and authenticates each time. Here `openStreamAsync` is the application's connection factory. The reconnecting link owns the clients it creates.

<!-- Compiled with the examples, not shown.
```csharp example: reconnect
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;

Func<CancellationToken, Task<Stream>> openStreamAsync = static _ => Task.FromResult(Stream.Null);
IObserver<DatabaseLinkConnectionState> stateObserver = null!;
var serverName = "db.example.internal";
X509Certificate2 clientCertificate = null!;
X509Certificate2Collection? serverRoots = null;
CancellationToken stop = default;
```
-->

```csharp continue: reconnect
await using var link = new ReconnectingDatabaseLink(async token =>
{
    // Limit each attempt, so that a silent address cannot hold up the next one.
    using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
    attempt.CancelAfter(TimeSpan.FromSeconds(15));
    var transport = await openStreamAsync(attempt.Token);
    return await DatabaseLinkClient.ConnectReactiveAsync(
        transport, serverName, clientCertificate, serverRoots, attempt.Token);
});

using var status = link.ConnectionState.Subscribe(stateObserver);
await foreach (var result in link.WatchQueryAsync("orders.open", stop))
{
    Console.WriteLine($"Received {result.Rows.Length} rows at {result.Version}");
}
```

Use an `IObserver<DatabaseLinkConnectionState>` for `stateObserver`. Mark cached data stale while reconnecting. Wait for the new snapshot before treating it as current. A replacement database may have a different version history. Transport failures and timed-out attempts trigger retries. The delay grows from 100 milliseconds to at most five seconds with random jitter, and starts again after a connection was usable for ten seconds. Authentication and protocol failures end the link and require intervention. The link never sends a command twice.

An exception of `ExecuteAsync` tells whether a command can have been executed:

| Situation | Exception | Command |
| --- | --- | --- |
| Canceled before it was sent | `OperationCanceledException` | Not executed. |
| Canceled after submission to the writer | `OperationCanceledException` whose message ends with **The operation may have completed on the server.** | Unknown. Cancellation stops the wait while the connection can still deliver the command. |
| Connection lost after it was sent | `IOException` with the same sentence | Unknown. |
| Client disposed after it was sent | `ObjectDisposedException` with the same sentence | Unknown. |
| Invalid answer of the server | `InvalidDataException` with the same sentence | Unknown. The link has ended and does not connect again. |
| Refused by the host | `UnauthorizedAccessException` | Not executed. |
| Reported as failed by the host | `InvalidOperationException` | It ran and failed, its answer was too large, or the queue of the host was full. |

Reconcile an unknown outcome before you decide whether to send another command.

## Delivery and resource limits

- A session supports up to 32 concurrent subscriptions. Cancellation or disposal ends the selected watch and leaves the connection open for the others. Dispose the client to end the session.
- Commands of one session run in order. `DatabaseLinkClient` sends up to 32 commands without an answer and lets further calls wait. For other clients, the host keeps up to 1,024 commands. It refuses the next one at once with an error and does not run it. When a caller stops waiting after submission, its command holds a place until the reply arrives. If 100 seconds pass without that reply, the client ends the connection with an `IOException` even if other messages still arrive. Heartbeats and the end of a watch can pass waiting commands. A failed write closes the connection and releases all waiters.
- When a client disconnects, the host cancels its running command and drops the waiting ones. A command that reached its commit stays committed.
- Identical registered queries under one operation name share a producer on the same server. Each subscriber has a bounded pending slot. Slow clients can skip versions. Use this for current state, not a durable audit trail.
- Each result is a full JSON array with the [secure link scalar and row limits](SecureDatabaseLinks.md). Projection is evaluated against a committed database snapshot. The host can publish the same rows at a newer version. JSON values do not preserve every SQL type.
- The client sends a heartbeat every 30 seconds. A 100-second deadline detects peers that stop sending, and the host also ends a session whose client accepts no data for that time. These messages do not run SQL. Host session deadlines still apply.
- For the [desktop application](ui-guide/sharing.md), open an authorized shared query or a dashboard backed by that query. For an ordinary request-only host, rerun queries in the operation page or editor. Live dashboard tiles require advertised snapshot support.

## V1 wire format

The reserved operation `reactivedb.subscribe` selects the reactive capability. A successful host sends the two bytes `00 01` inside an ordinary length-prefixed response. Both modes use protocol **V1**. Open a separate connection if the server declines the capability and ordinary requests are still useful.

Each subsequent frame keeps the four-byte big-endian length. Its body contains a one-byte kind, a four-byte signed correlation ID, an eight-byte signed snapshot version and the payload. Integers use network order. The body limit is 1 MiB including the 13-byte header. Use positive client-assigned identifiers, zero for heartbeats, and version zero except for snapshots and updates.

| Sender | Kind | Payload |
| --- | --- | --- |
| Client | Subscribe (1), Execute (3) | Registered ASCII operation name |
| Client | Unsubscribe (2), Ping (4) | Empty |
| Host | Result (5) | JSON rows or affected count |
| Host | Snapshot (6), Update (7) | Full JSON rows for the supplied version |
| Host | Denied (8), Error (9), Completed (10), Pong (11) | Empty |

The first snapshot acknowledges a subscription and later row messages are updates. A reply with an identifier or kind that cannot belong to its request, a duplicate command reply, an invalid snapshot sequence, or malformed framing ends the connection with a protocol error. Late snapshots, updates and terminal subscription replies are ignored for watches that have ended. A command identifier stays in use until its answer. The client can use it again as soon as it has the answer. Another request with it before the host starts to write the answer, or an unsubscribe for it, is a protocol error. No message transfers arbitrary SQL, replicates a database or promises event replay.

## Verify ReactiveDB subscriptions

Run the focused TUnit suites from the repository root after restoring packages. The sharing tests use headless Avalonia and real local connections. The network tests exercise TLS on loopback. They do not test routing or firewall settings between your sites.

```powershell
dotnet build ReactiveDB.slnx -c Release -warnaserror
foreach ($framework in 'net10.0', 'net11.0') {
    dotnet run --no-build --project tests/ReactiveDB.Tests -c Release -f $framework -- --treenode-filter '/*/*/*DatabaseLink*/*'
    foreach ($suite in '*Link*', '*Dashboard*', 'ShareTests') {
        dotnet run --no-build --project tests/ReactiveDB.UI.Tests -c Release -f $framework -- --treenode-filter "/*/*/$suite/*" --maximum-parallel-tests 1
    }
}
```

For a check across sites, open the same published query in two clients. Commit a change on the host and confirm that both clients update without a manual refresh. Disconnect one client, commit another change and reconnect. The returning client should receive the current rows. Withdraw its access and verify that only the authorized client continues receiving results.
