# ReactiveDB connectivity diagrams

Start with the process that owns the database. Code in that process can read snapshots, make changes and subscribe to updates. Other processes call operations that the host chooses to expose.

| What do you want to connect? | Diagrams |
| --- | --- |
| One application and its subscribers | [Local reads and writes](#local-reads-and-writes) · [Reactive subscriptions](#reactive-subscriptions) |
| Several applications and one database | [Same computer](#same-computer) · [Local network](#local-network) · [Internet](#internet) |
| Several databases and applications | [One app with multiple sites](#one-app-with-multiple-sites) · [Two sites with local clients](#two-sites-with-local-clients) |
| A remote writer and a live dashboard | [Reactive updates over links](#reactive-updates-and-remote-refresh) |
| Two factories and a central site | [Six factory flow diagrams](FactoryFlows.md) |
| More data sources | [SQL attachments](#sql-attachments) · [Live providers](#live-providers) · [File formats](#file-formats) · [File transfers](#file-transfers) |

Follow the arrowheads to see which way requests, results or data travel. Select any diagram to open the full-size SVG.

## Factory data flows

[![Two factories send production observations to a central collection service. Each production service receives its own configuration updates.](diagrams/flow-factories.svg)](diagrams/flow-factories.svg)

[Follow all six flows](FactoryFlows.md) to see how the applications read, write and subscribe at each site, including what happens when a connection drops.

[Deploy the three sites](FactorySites.md) to try these flows across a LAN or routed internet connection.

## Local reads and writes

[![An order screen reads a committed snapshot while checkout writes to the same in-memory or file-backed database.](diagrams/embedded.svg)](diagrams/embedded.svg)

Share one open handle among callers in the process. Use `Current` for consistent reads and `WriteAsync` for a group of changes that must commit together. See [typed rows](../README.md#read-and-write-typed-rows) and [file-backed databases](../README.md#file-backed-databases).

## Reactive subscriptions

[![A successful write publishes a new version. A dashboard observes versions 41 through 44 while a slower logger sees 41 and 44.](diagrams/reactive.svg)](diagrams/reactive.svg)

Use `WatchAsync` for snapshots or `ObserveQuery(sql, token)` for versioned SQL results on a `Database` or `DatabaseFile`. Each subscriber starts independently. A watch suits a display that needs the latest state. An audit log that needs every change must record those events separately.

`ToSignal()` turns an async sequence into an observable. `ForEachSignal` awaits each callback in order. For writes, `ExecuteSqlSignal` returns a count and `ExecuteReturningSignal` emits affected rows. **Each subscription runs the command again.** See the [reactive guarantees](ReactiveContracts.md) and [SQL subscription example](../README.md#sql-writes-and-reactive-subscriptions).

## Same computer

[![Two processes use separate loopback sessions to query and update one database owned by a host process.](diagrams/loopback.svg)](diagrams/loopback.svg)

A file-backed database holds an exclusive lease. For separate processes, open the file once and serve both through a link. A desktop user can [share a database](ui-guide/sharing.md) or [open a private read-only copy](ui-guide/opening-sources.md#open-a-database-that-another-program-uses). The copy does not follow subsequent writes.

## Local network

[![A packing desk requests JSON rows and a supervisor runs a command on the same warehouse host over separate LAN connections.](diagrams/lan.svg)](diagrams/lan.svg)

The host accepts a connection and runs `DatabaseLinkServer.ServeAsync` for each session. Each app calls `DatabaseLinkClient.ConnectAsync`, then `ExecuteAsync` with an operation name. With one client, follow either lane. With several, the host checks each client's certificate fingerprint and permission for every operation.

Names such as `orders.list` and `orders.reopen` are examples. The host registers the fixed SQL and decides which rows a command affects. Clients cannot supply SQL or parameters. See the [working client and server example](SecureDatabaseLinks.md#hosting-and-calling).

## One app with multiple sites

[![A hub calls a named query at depot A and a named command at depot B. The hub can store a separate summary locally.](diagrams/sites.svg)](diagrams/sites.svg)

On a LAN, one application can connect to several hosts and combine their replies in application code. The same pattern works across reachable internet endpoints. To query both depots, register a query at each and issue two calls.

**Clustering boundary.** These are independent databases linked by applications. ReactiveDB links provide no automatic replication, peer discovery, failover, federated SQL joins or distributed commit. If one write succeeds and another fails, the application must reconcile the results. See [link limitations](SecureDatabaseLinks.md#limitations).

## Internet

[![Remote apps use mutual TLS to access an authorized query and command on one site database.](diagrams/internet.svg)](diagrams/internet.svg)

The application provides connected duplex streams. The deployment supplies reachable endpoints, routing, firewall rules and certificate trust. The server denies operations by default. Limit connections and set deadlines. If a command loses its connection or receives an invalid reply after submission, check the resulting state before issuing it again. When only HTTPS passes the network, use [WebSocket links](WebSocketLinks.md). They also work from a browser behind a reverse proxy with TLS, which [tests in three browser engines](ExtendedPlatforms.md#browser-runs) check on one computer. A deployed proxy with its own time limits needs its own check. Native links with explicit client certificates connect directly. Native `wss` links using platform TLS settings can use the configured proxy. `ReconnectingDatabaseLink` retries temporary proxy refusals and stops after a permanent refusal. Native clients do not follow redirects. See the [transport and response limits](SecureDatabaseLinks.md).

## Reactive updates and remote refresh

[![A remote write updates local observers and live subscribers to authorized named queries.](diagrams/refresh.svg)](diagrams/refresh.svg)

Ordinary named-operation calls keep their request/reply behavior. Opt in to reactive mode with `ConnectReactiveAsync` to subscribe to an authorized, allowlisted query using `WatchQueryAsync` or `ObserveQuery`. The same mutual TLS connection carries requests, replies and versioned full query snapshots. Slow consumers receive the latest coalesced state; this is not durable replay or an audit feed. See [reactive links](ReactiveLinks.md).

### Multiplexed LAN subscriptions

[![Two named query subscriptions and command replies share one mutual TLS session.](diagrams/lan-subscriptions.svg)](diagrams/lan-subscriptions.svg)

Each subscription identifies a named query; clients still cannot supply SQL or subscribe to commands. Authorization and limits apply to the shared operations.

### Internet reconnect

[![After a dropped Internet session, a new authenticated connection restores query subscriptions and receives current snapshots.](diagrams/internet-reconnect.svg)](diagrams/internet-reconnect.svg)

`ReconnectingDatabaseLink` restores query subscriptions after reconnecting. It receives current full snapshots, without replaying missed versions. It does not retry commands. The exception says when a command may have completed. Check the data before deciding whether to issue it again. A failed write ends the connection and releases its waiters. Transport failures can trigger a reconnect. A protocol violation ends the link. A WebSocket close attempt has a two-second deadline, after which the client aborts an unfinished handshake.

## SQL attachments

[![A connection can attach an in-memory database, a local ReactiveDB file or explicitly granted read-only live tables.](diagrams/attach.svg)](diagrams/attach.svg)

Use a connection-local alias to join tables across catalogs. `AttachAsync` can also borrow an existing `Database` or `DatabaseFile`. Native file paths require a trusted `attachmentRoot`. Each database supplies its own snapshot. Create the aliases again on a new connection. See [attached databases](Attachments.md).

## Live providers

[![SQLite, PostgreSQL, MySQL and SQL Server adapters expose selected tables for reads. Direct provider calls handle writes.](diagrams/providers.svg)](diagrams/providers.svg)

The host calls `RegisterLiveDatabaseAsync` with the readers it wants to expose. SQL can then use `ATTACH 'live:source' AS ext (READ_ONLY)`. To change the source, use a separate provider command. See [live attachment setup](SqlIntegration.md#live-database-attachments), [optional adapters](LiveDatabases.md) and [SQLite snapshots](SqliteSnapshots.md).

The [desktop source guide](ui-guide/opening-sources.md) distinguishes **Attach** for native databases from **Combine** for working with other sources. A shared database link exposes operations only.

## File formats

[![The desktop app reads delimited text, JSON, Excel, Arrow IPC, Parquet, ORC, Avro, Delta Lake and Iceberg sources.](diagrams/formats.svg)](diagrams/formats.svg)

Data files are query inputs or import sources. For whole files, `read_text` and `read_blob` return content and metadata. For Excel, Avro, ORC, Iceberg and Delta Lake, register the corresponding SQL reader. See [local file queries](SqlFileQueries.md), [reader factories](SqlIntegration.md#managed-files-under-a-granted-root) and [Arrow IPC](../README.md#arrow-ipc-import-and-export).

## File transfers

[![Local and HTTP sources can supply data and receive supported exports. The desktop app downloads S3 objects before opening them.](diagrams/files.svg)](diagrams/files.svg)

Use `QueryFilesSqlAsync` for a query, or `COPY FROM` and `COPY TO` for supported transfers. HTTP SQL access requires an explicit host grant for each method and URL. The desktop app can also download a single web file or browse a publicly listable S3-compatible bucket. See [HTTP queries and COPY](SqlIntegration.md#http-file-queries-and-copy) and [S3 downloads](ui-guide/opening-sources.md#open-files-from-s3-storage).

## Two sites with local clients

[![Office and warehouse applications each use their own LAN host. The office host also queries the warehouse over a separate internet link.](diagrams/network.svg)](diagrams/network.svg)

The office host plays two roles. It serves local order clients and acts as a client of the warehouse. If the internet link fails, local work can continue where it has no remote dependency. The office must reconnect and receive a current result before treating warehouse stock as current. Subscription restoration can obtain that snapshot.
