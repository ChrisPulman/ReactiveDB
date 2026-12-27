# Factory data flows

Follow a production count from a machine to the central office, then follow a recipe change back to the factory. Each diagram opens at full size. The arrows show where data travels. A client can open a connection and receive data in the opposite direction.

| Follow a flow | What happens |
| --- | --- |
| [Two factories and a central site](#two-factories-and-a-central-site) | Each factory reports production and receives its own settings. |
| [Inside one application](#inside-one-application) | One write updates two local subscribers. |
| [Two operators on a LAN](#two-operators-on-a-lan) | Both operators can change the line state and see the result. |
| [One dashboard across the internet](#one-dashboard-across-the-internet) | The office watches two independent databases. |
| [A recipe change](#a-recipe-change) | A factory checks a new setting before applying it. |
| [After a connection drops](#after-a-connection-drops) | The dashboard recovers the current count without polling. |

## Run the C# examples

For three independent processes with persistent databases, follow [Run the factories and central on separate computers](FactorySites.md). It includes certificate provisioning, network configuration and a disconnect exercise.

From the repository root, use the .NET 11 SDK to run [FactoryFlows](../samples/FactoryFlows/Program.cs). Choose `net10.0` instead if you want to run on the .NET 10 runtime.

```sh
dotnet run --project samples/FactoryFlows -c Release -f net11.0
```

Omit the example name to run all six. Each diagram below includes a command for just that flow and a C# walkthrough with a link to the complete method. The excerpts use the sample’s helpers and omit some output and error checks for clarity. Each run creates fresh in-memory databases. No existing data or installed certificates are needed.

The network examples use real TCP sockets on loopback so you can run both ends on one computer. [DemoCertificates.cs](../samples/FactoryFlows/DemoCertificates.cs) creates a temporary private root per demo network, a localhost server certificate and two client certificates. [DemoNetwork.cs](../samples/FactoryFlows/DemoNetwork.cs) accepts a socket and starts the host before connecting the client. Here are the two calls on opposite ends of the connection.

<!-- Compiled with the examples, not shown.
```csharp example: flows
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB;

await Flows.LocalAsync(new Database(), default);

static class Flows
{
    const string Total = "shift.total";
    const int FirstCount = 42;
    const int SecondCount = 38;
    const int NextCount = 43;
    const int RecoveredCount = 46;
    static readonly CancellationTokenSource _stop = new();
    static readonly (X509Certificate2 Server, X509Certificate2 Root) _keys = default;

    static Task<long> ReadAsync(IAsyncEnumerator<QueryObservation> rows, int expected) => Task.FromResult((long)expected);

    static Task<long> ReadCountAsync(DatabaseSnapshot snapshot, CancellationToken token) => Task.FromResult(snapshot.Version);

    static Task ApplyAsync(Database factory, IAsyncEnumerator<QueryObservation> plans, int site, CancellationToken token) => Task.CompletedTask;

    static DatabaseLinkServer Publish(Database database, string client) =>
        new(database, new Dictionary<string, string>(), new Dictionary<string, string>());

    sealed class Network
    {
        internal string A => "A";

        internal string B => "B";

        internal void Disconnect() => _stop.Cancel();

        internal Task<DatabaseLinkClient> ConnectAsync(DatabaseLinkServer server, string client, CancellationToken token) =>
            Task.FromException<DatabaseLinkClient>(new NotSupportedException());
    }

    static async Task<DatabaseLinkClient> ConnectAsync(
        DatabaseLinkServer server, TcpClient host, TcpClient client, X509Certificate2 certificate, CancellationToken token)
    {
```
-->

```csharp continue: flows
// Host task, one per accepted connection
await server.ServeAsync(host.GetStream(), _keys.Server, [_keys.Root],
    X509RevocationMode.NoCheck, _stop.Token);

// Client task, using the certificate for this application
return await DatabaseLinkClient.ConnectReactiveAsync(
    client.GetStream(), "localhost", certificate, [_keys.Root],
    X509RevocationMode.NoCheck, token);
```

The temporary root has no revocation service. Keep `NoCheck` confined to this isolated demo. For a LAN or internet deployment, separate the listener and client, connect to the host's actual DNS name, supply the proper trust roots and use the [normal certificate checks](SecureDatabaseLinks.md#hosting-and-calling).

**How the examples wait for data.** The first `MoveNextAsync()` starts a watch and waits for its initial snapshot. Later calls wait for pushes on that same watch. The sample's `ReadAsync` helper checks the expected value in a pushed row. It does not send a read request. Each example stops after a few changes and has a 60-second deadline.

## Two factories and a central site

[![A collection service saves current production counts from factories A and B. The central subscription manager sends each factory its own settings.](diagrams/flow-factories.svg)](diagrams/flow-factories.svg)

**Production flows in.** Each factory publishes a named query for the current shift count. A collection service at the central site subscribes to both queries. It saves the latest result for each factory and shift in the central database. The local human–machine interface (HMI) continues to show its own count.

**Configuration flows out.** Each factory’s production service subscribes to a settings query at the central site. It validates the result and writes approved changes to its local database. The subscription manager distributes query results. The receiving application decides what to store.

Each site owns its database. This example uses [V1 reactive links](ReactiveLinks.md) in both directions over mutually authenticated TLS (mTLS). The collection service opens connections to the factories. The factories open separate connections to the central host for settings. Each host must be reachable by its clients.

### Run [`FactoriesAsync`](../samples/FactoryFlows/Flows.cs#L34)

```sh
dotnet run --project samples/FactoryFlows -c Release -f net11.0 -- factories
```

The collection service subscribes to both hosts. The `Publish` helper registers `shift.total` for the collection certificate. A separate pair of links carries settings back to the factories.

<!-- Compiled with the examples, not shown.
```csharp continue: flows
    }

    static async Task FactoriesAsync(Database first, Database second, Database central, Network collection, CancellationToken token)
    {
```
-->

```csharp continue: flows
await using var a = await collection.ConnectAsync(
    Publish(first, collection.A), collection.A, token);
await using var b = await collection.ConnectAsync(
    Publish(second, collection.A), collection.A, token);
await using var countsA = a.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);
await using var countsB = b.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);

var unitsA = await ReadAsync(countsA, FirstCount);
var unitsB = await ReadAsync(countsB, SecondCount);
await central.ExecuteSqlAsync(string.Create(System.Globalization.CultureInfo.InvariantCulture,
    $"UPDATE sites SET units = {unitsA} WHERE site = 1"), token);
await central.ExecuteSqlAsync(string.Create(System.Globalization.CultureInfo.InvariantCulture,
    $"UPDATE sites SET units = {unitsB} WHERE site = 2"), token);
```

The sample models one shift. Central storage starts at 42 and 38, then A advances to 43. The two production services apply revisions 6 and 8. Only typed integers from validated rows enter the local updates.

## Inside one application

[![A service commits 42 units. A one-time read returns 42, while the counter and alert rule keep watching.](diagrams/flow-local.svg)](diagrams/flow-local.svg)

The production service records the 42nd unit. An operator who reads the total once sees 42. The live counter and alert rule stay subscribed. When the next unit arrives, both can react to the new committed state without a timer or a network connection.

### Run [`LocalFlow.RunAsync`](../samples/FactoryFlows/LocalFlow.cs)

```sh
dotnet run --project samples/FactoryFlows -c Release -f net11.0 -- local
```

Local readers share the database process, so they need no network link. Read once from `Current`, then give the counter and alert separate cursors.

<!-- Compiled with the examples, not shown.
```csharp continue: flows
    }

    internal static async Task LocalAsync(Database database, CancellationToken token)
    {
```
-->

```csharp continue: flows
var read = await ReadCountAsync(database.Current, token);
await using var counter = database.WatchAsync(token).GetAsyncEnumerator(token);
await using var alert = database.WatchAsync(token).GetAsyncEnumerator(token);

// Receive each initial snapshot before the next write.
if (!await counter.MoveNextAsync() || !await alert.MoveNextAsync())
    throw new InvalidOperationException("A local watch ended.");

await database.ExecuteSqlAsync("UPDATE production SET units = units + 1", token);
if (await counter.MoveNextAsync() && await alert.MoveNextAsync())
{
    var displayed = await ReadCountAsync(counter.Current, token);
    var measured = await ReadCountAsync(alert.Current, token);
    Console.WriteLine($"Read {read}, counter {displayed}, alert {measured}");
}
```

The one-time read stays at 42. The two live consumers receive 43. Each query uses the specific snapshot delivered to that consumer.

## Two operators on a LAN

[![Terminal A can pause the line and terminal B can resume it. Both watch the same status query on the LAN host.](diagrams/flow-lan.svg)](diagrams/flow-lan.svg)

The host grants both terminals access to the `line.status` query. Terminal A calls the registered `line.pause` command. After the change commits, both terminals receive the paused state. Later, terminal B calls `line.resume` and both see the running state.

The command reply goes to the caller. Each authorized subscriber receives the query result independently. The operation names in these examples are defined by the application.

### Run [`LanAsync`](../samples/FactoryFlows/Flows.cs#L86)

```sh
dotnet run --project samples/FactoryFlows -c Release -f net11.0 -- lan
```

Register fixed SQL on the host. Only `line.status` is subscribable. Each client certificate grants a different command.

<!-- Compiled with the examples, not shown.
```csharp continue: flows
    }

    static async Task LanAsync(Database db, Network network, CancellationToken token)
    {
        static Task BothAsync(int paused) => Task.CompletedTask;
```
-->

```csharp continue: flows
const string status = "line.status";
const string pause = "line.pause";
const string resume = "line.resume";
var server = new DatabaseLinkServer(
    db,
    new Dictionary<string, string> { [status] = "SELECT paused FROM line" },
    new Dictionary<string, string>
    {
        [pause] = "UPDATE line SET paused = 1",
        [resume] = "UPDATE line SET paused = 0"
    },
    (id, name, _) => ValueTask.FromResult(
        (id == network.A && name is status or pause) ||
        (id == network.B && name is status or resume)),
    subscriptions: [status]);

await using var a = await network.ConnectAsync(server, network.A, token);
await using var b = await network.ConnectAsync(server, network.B, token);
var initial = await a.ExecuteAsync(status, token); // One-time JSON read
await using var left = a.WatchQueryAsync(status, token).GetAsyncEnumerator(token);
await using var right = b.WatchQueryAsync(status, token).GetAsyncEnumerator(token);

// BothAsync waits for and checks one push from each cursor.
await BothAsync(0);
_ = await a.ExecuteAsync(pause, token);
await BothAsync(1);
_ = await b.ExecuteAsync(resume, token);
await BothAsync(0);
```

Both terminals report 0, then 1, then 0. For each command, the caller also receives a separate reply with the affected row count.

## One dashboard across the internet

[![The office dashboard watches shift.total at each factory over a separate secure connection. The tiles show 42 and 38 units.](diagrams/flow-remote.svg)](diagrams/flow-remote.svg)

The dashboard can connect directly to both hosts without a central database. It opens one [secure link](SecureDatabaseLinks.md) per factory and watches `shift.total` on each. Keep the site identity with each result. The two counts can arrive at different times, and their snapshot versions are local to each database.

### Run [`RemoteAsync`](../samples/FactoryFlows/Flows.cs#L127)

```sh
dotnet run --project samples/FactoryFlows -c Release -f net11.0 -- remote
```

Each host uses the same query name. Keep a separate connection and cursor per site.

<!-- Compiled with the examples, not shown.
```csharp continue: flows
    }

    static async Task RemoteAsync(Database first, Database second, Network network, CancellationToken token)
    {
```
-->

```csharp continue: flows
await using var a = await network.ConnectAsync(Publish(first, network.A), network.A, token);
await using var b = await network.ConnectAsync(Publish(second, network.A), network.A, token);
await using var left = a.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);
await using var right = b.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);

var unitsA = await ReadAsync(left, FirstCount);
var unitsB = await ReadAsync(right, SecondCount);
await first.ExecuteSqlAsync("UPDATE production SET units = units + 1", token);
unitsA = await ReadAsync(left, NextCount);
```

A changes from 42 to 43 while B stays at 38. The example waits only for the tile it changed. In a continuously running dashboard, give each tile its own asynchronous consumer so a quiet site cannot delay the other.

For a long-lived tile, replace the fixed sequence of reads with this consumer. Run one instance per link and cancel its token when the tile closes.

<!-- Compiled with the examples, not shown.
```csharp continue: flows
    }
```
-->

```csharp continue: flows
static async Task ShowTileAsync(string site, DatabaseLinkClient link, CancellationToken stop)
{
    await foreach (var snapshot in link.WatchQueryAsync("shift.total", stop))
    {
        Console.WriteLine($"{site} now has {snapshot.Rows.Single()["units"]} units");
    }
}
```

## A recipe change

[![The planner saves recipe 7. Factory A checks the line and revision, writes the approved recipe locally and updates its operator display.](diagrams/flow-config.svg)](diagrams/flow-config.svg)

A planner approves recipe 7 for Factory A. The central host publishes the current recipe through a query granted to Factory A. The production service checks the line identifier and revision before committing the recipe locally. The HMI shows the locally applied revision, so an operator can distinguish an approved recipe from one already in use.

### Run [`ConfigAsync`](../samples/FactoryFlows/Flows.cs#L148)

```sh
dotnet run --project samples/FactoryFlows -c Release -f net11.0 -- config
```

The host grants `recipe.a` only to client A. The service reads the initial revision and waits on the same subscription after the planner changes the recipe.

<!-- Compiled with the examples, not shown.
```csharp continue: flows
    static async Task ConfigAsync(Database central, Database factory, DatabaseLinkServer server, Network network, CancellationToken token)
    {
```
-->

```csharp continue: flows
await using var link = await network.ConnectAsync(server, network.A, token);
await using var plans = link.WatchQueryAsync("recipe.a", token).GetAsyncEnumerator(token);
await ApplyAsync(factory, plans, 1, token);
await central.ExecuteSqlAsync("UPDATE plans SET revision = 7 WHERE site = 1", token);
await ApplyAsync(factory, plans, 1, token);

var row = await factory.Current.QuerySql(
    "SELECT revision FROM production", token).SingleAsync(token);
```

The [application check](../samples/FactoryFlows/Flows.cs#L251) verifies the site and a positive integer revision, then updates only older revisions. The local read confirms the change from 6 to 7.

## After a connection drops

[![The office marks 42 units stale while production reaches 46. After reconnection, the restored query delivers 46.](diagrams/flow-reconnect.svg)](diagrams/flow-reconnect.svg)

Read from top to bottom. The last known count is 42 when the link fails. Production continues locally. The dashboard marks 42 as stale until `ReconnectingDatabaseLink` restores the watch and a fresh snapshot arrives with 46.

The dashboard can replace 42 with 46 directly. **Do not add 46 to the old total.** Intermediate versions can be skipped. If a command reply was lost, check the resulting state before deciding whether to submit it again.

### Run [`ReconnectAsync`](../samples/FactoryFlows/Flows.cs#L177)

```sh
dotnet run --project samples/FactoryFlows -c Release -f net11.0 -- reconnect
```

The connection factory opens a fresh socket on every attempt. A gate holds the replacement connection until the offline change has committed.

<!-- Compiled with the examples, not shown.
```csharp continue: flows
    }

    static async Task ReconnectAsync(Database db, DatabaseLinkServer server, Network network, CancellationToken token)
    {
```
-->

```csharp continue: flows
var online = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var attempts = 0;
await using var link = new ReconnectingDatabaseLink(async stop =>
{
    attempts++;
    if (attempts > 1)
        await online.Task.WaitAsync(stop);

    return await network.ConnectAsync(server, network.A, stop);
});

await using var watch = link.WatchQueryAsync(Total, token).GetAsyncEnumerator(token);
var last = await ReadAsync(watch, FirstCount);
network.Disconnect();
await db.ExecuteSqlAsync("UPDATE production SET units = 46", token);
online.SetResult();
var current = await ReadAsync(watch, RecoveredCount);
```

<!-- Compiled with the examples, not shown.
```csharp continue: flows
    }
}
```
-->

The original cursor returns 42 before the outage and 46 after recovery. The gate simulates network availability. A deployed application can let the connection factory connect immediately and use `ConnectionState` to mark cached data stale.

See [all connectivity diagrams](Connectivity.md), [subscription code and delivery limits](ReactiveLinks.md) and [desktop sharing](ui-guide/sharing.md).
