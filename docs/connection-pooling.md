# Pooled SQL connections

Create one pool for a host-owned `Database` or open `DatabaseFile`. Keep the store open until every borrower has returned. Existing direct connections keep their current lifetime and behavior.

```csharp
using System;
using System.Linq;
using System.Threading;
using ReactiveDB;

var database = new Database();

await using var pool = new DatabaseConnectionPool(database, maximumSize: 4);

var token = CancellationToken.None;

var timeout = TimeSpan.FromSeconds(1);

await using var lease = await pool.RentAsync(timeout, token);

_ = await lease.ExecuteSqlAsync("SET VARIABLE answer = 42", token);

var row = await lease.QuerySql("SELECT getvariable('answer') AS n", token).SingleAsync(token);

await Console.Out.WriteLineAsync(row["n"]?.ToString());
```

The two-argument constructor uses the trusted local owner. Pass a host-authenticated principal as the third argument to use the restricted `DatabaseSqlSession` statement surface. Each checkout validates CONNECT. Restricted sessions use the existing role checks for binding, writes and row delivery. Explicit transaction control, live attachments and credential registration are owner features. The pool never authenticates a username supplied by SQL.

## Admission and lifetime

Each pool binds the exact store object, its file identity and open mode, host registrations and principal for life. A slot also captures the extension activation generation and shared snapshot version. Any committed change, including a role or schema change, conservatively retires older idle slots. Ordinary writes can therefore reduce reuse. A healthy slot retains its storage delegates, serialization gate and empty cursor registry. Every checkout creates a new logical SQL environment.

`RentAsync()` waits indefinitely. Overloads accept a cancellation token, a timeout or both. A zero timeout tries once. Waiting borrowers receive capacity in arrival order. Cancellation and timeout release the queue position. Use one lease per concurrent unit of work. A watch observes an initial query and refreshes on primary store commits. Enumerate live sources with cancellation-aware providers so shutdown can drain them.

Disposing a lease invalidates its handle and deferred queries, cancels work, waits for the active operation and closes owned cursors before returning capacity. Repeated disposal is harmless. Cleanup failures discard the resource and surface as an `AggregateException`. Disposing the pool releases idle slots, fails waiting and future rents, and returns immediately. Existing leases remain usable until returned, when their slots are discarded. The pool never closes the host store.

## Session reset inventory

| State | Return behavior |
| --- | --- |
| Transaction, failed flag, staged writes, savepoints and transaction clock | Dispose the private connection and abandon the staged transaction. Only explicit commits and successful autocommit writes survive. |
| Readers, active commands, live scans, watch waits and cancellation registrations | Cancel the lease token, drain the gate, dispose registered engine cursors and clear the registry. |
| Temporary tables, views, their indexes and dependencies, temporary macros | Drop the private catalog overlay. Publication separates temporary objects from shared changes. Direct host temporary objects remain private to the host. |
| SQL PREPARE templates, parameter names, types and bound values | Release both the SQL session and any principal-specific prepared registry. EXECUTE arguments live only for one invocation. |
| Variables, search path, statement limits and settings including time zone, memory, spill and extension types | Replace the entire SQL session. Settings revert to engine defaults. |
| USE selection, attached databases, live table and stream grants | Dispose the connection, detach its catalogs and clear registered capabilities. Pooled leases do not inherit the host file transfer root or remote file adapter. |
| Random seed, sequence evaluation context and statement diagnostics | Replace the random owner and discard statement contexts. Preserve the underlying encryption and temporary-file protection requirements. Committed sequence values belong to the database. |
| Diagnostic settings, log directory, counters, events, CSV rejects and scans | Discard the session log and reject store. Previously written external logs remain under host control. |
| Parquet read and write credential callbacks | Release the entire lease-local profile registry. Host-owned keys remain the host's responsibility. |

The [acceptance tests](../tests/ReactiveDB.Tests/PooledDatabaseConnectionTests.cs), [session tests](../tests/ReactiveDB.Tests/PooledSessionStateTests.cs), [catalog tests](../tests/ReactiveDB.Tests/PooledCatalogTests.cs) and [queue tests](../tests/ReactiveDB.Tests/DatabaseConnectionPoolTests.cs) exercise these boundaries.
