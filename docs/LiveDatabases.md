# Live databases

Version 0.1.0-beta.1 is a prerelease for evaluation. It is not a stable release and does not promise production readiness.

Install the adapter you need. It references `ReactiveDB.Relational`:

```shell
dotnet add package ReactiveDB.Sqlite --prerelease
dotnet add package ReactiveDB.PostgreSql --prerelease
dotnet add package ReactiveDB.MySql --prerelease
dotnet add package ReactiveDB.SqlServer --prerelease
```

For the shared API alone, use `dotnet add package ReactiveDB.Relational --prerelease`.

The optional `ReactiveDB.Sqlite`, `ReactiveDB.PostgreSql`, `ReactiveDB.MySql`, and `ReactiveDB.SqlServer` packages expose live database operations over `ReactiveDB.Relational`. Use them to query and update a provider-backed database or import rows into ReactiveDB. They do not automatically subscribe to source changes.

See [live metadata](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/LiveMetadata.md) to inspect schemas, views, triggers and key definitions before migration. MySQL index discovery targets MySQL 8.0.13 or newer. SQLite table options require SQLite 3.37 or newer.

See [SQLite access](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/SqliteAccess.md) to inspect indexes, columns within an index and foreign keys before importing tables.

Each adapter supplies catalog discovery and table reads for its database dialect. `RelationalDatabase` supplies parameterized commands, streaming queries, and transaction callbacks. These packages do not bundle an ADO.NET provider. Your application selects, references, configures, and deploys a compatible provider, including any native dependencies it requires.

| Optional package | Entry point | Example schema argument |
| --- | --- | --- |
| ReactiveDB.Sqlite | `SqliteLive.Connect` | `main` |
| ReactiveDB.PostgreSql | `PostgreSqlLive.Connect` | `public` |
| ReactiveDB.MySql | `MySqlLive.Connect` | `null` for the current database |
| ReactiveDB.SqlServer | `SqlServerLive.Connect` | `dbo` |

All types below use the `ReactiveDB` namespace.

## Supply a connection factory

The caller supplies a factory returning a **new, closed** `DbConnection` for every invocation. Ownership of each returned connection transfers to the operation, which opens and disposes it. Do not return a shared connection or wrap the connection in a `using` inside the factory. The factory itself and its configuration remain application-owned. Provider connection pooling remains provider-controlled.

This method accepts your configured factory and cancellation token explicitly; it does not assume a provider registration or embed credentials:

```csharp
using System.Data.Common;
using ReactiveDB;

namespace Examples;

public static class PrintSqliteTablesExample
{
    public static async Task PrintSqliteTablesAsync(
        Func<DbConnection> createSqliteConnection,
        CancellationToken cancellationToken)
    {
        var database = SqliteLive.Connect(createSqliteConnection);
        await foreach (var row in SqliteLive.TablesAsync(
            database, schema: "main", cancellationToken: cancellationToken))
        {
            Console.WriteLine(row["name"]);
        }
    }
}
```

Use the corresponding `Connect` method for the other providers. Each adapter requires an explicit schema argument and cancellation token. Each adapter offers `TablesAsync`, `ColumnsAsync`, and `ReadTableAsync`. Pass schema and table names separately as literal, unquoted identifiers. Helpers quote identifiers and parameterize catalog filters. Table reads have no guaranteed order; use an explicit query with `ORDER BY` when order matters. Catalog visibility depends on the connected user's permissions.

## Execute commands and stream queries

SQL executes in the selected provider, using that server's dialect and parameter conventions. Parameter values are bound through `DbParameter`; they are not substituted into SQL text. Do not interpolate caller values into SQL. Null parameter values become database nulls. Returned rows contain provider CLR values with database nulls represented as C# null. Alias duplicate output names, including names differing only in case.

The caller supplies an `Action<DbCommand>` that configures command text and provider options, plus parameter names appropriate for its provider. The operation owns the command; do not retain it after configuration:

```csharp
using System.Data.Common;
using ReactiveDB;

namespace Examples;

public static class PrintQueryExample
{
    public static async Task PrintQueryAsync(
        RelationalDatabase database,
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken)
    {
        await foreach (var row in database.QueryAsync(
            configure, parameters, cancellationToken))
        {
            foreach (var value in row)
            {
                Console.WriteLine($"{value.Key}: {value.Value}");
            }
        }
    }
}
```

`ExecuteAsync(configure, parameters, cancellationToken)` returns the provider's affected-row count. Query enumeration holds the reader, command, and connection until completion or disposal. `await foreach` disposes the enumerator on `break` or exceptions, and stopping early outside a transaction cancels the command so that the provider does not receive the remaining rows; manually obtained enumerators must also be disposed. Queries execute when enumerated. For example, a caller can pass `static command => command.CommandText = "SELECT 1 AS value"` as the configure argument and null parameters.

Applications that run statements written by their own users, such as query editors, can use `ExecuteSqlAsync(sql, parameters, cancellationToken)` and `QuerySqlAsync<T>(sql, parameters, project, cancellationToken)`. These methods run the text exactly as supplied, with the connection's permissions. Never build that text from other input; bind values as parameters.

Cancellation is passed to connection opening, commands, and row reads. Actual interruption depends on the provider. A cancellation request is not proof that a remote write never happened; reconcile application state before retrying writes.

## Stream multiple result sets

`RelationalDatabase.QueryMultipleAsync` executes one configured command and streams its result sets as `RelationalResult<IReadOnlyDictionary<string, object?>>` values. Each result has a zero-based `ResultIndex`, a zero-based `RowIndex` within that result set, and a `Value`. Empty result sets yield no rows but still count toward later result indexes. There is no separate event for an empty set.

```csharp
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class MultipleResultsExample
{
    public static async Task PrintAsync(RelationalDatabase database,
        Action<DbCommand> configure, IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken token)
    {
        await foreach (var result in database.QueryMultipleAsync(configure, parameters, token))
        {
            Console.WriteLine($"Set {result.ResultIndex}, row {result.RowIndex}");
            foreach (var field in result.Value)
            {
                Console.WriteLine($"{field.Key}: {field.Value}");
            }
        }
    }
}
```

Dictionary names are case-insensitive and must be unique within each set, even an empty one. Database null becomes C# null. The generic overload takes a projector receiving the result-set index and current `IDataRecord`, allowing different mapping by set and ordinal access even when column names repeat. Copy values before the callback returns and handle provider types and database nulls explicitly. For example, if each nonempty set has a first column:

```csharp
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class MultipleProjectedExample
{
    public static async Task PrintAsync(RelationalDatabase database,
        Action<DbCommand> configure, IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken token)
    {
        await foreach (var result in database.QueryMultipleAsync<object?>(configure, parameters,
            static (set, row) => row.IsDBNull(0) ? null : row.GetValue(0), token))
        {
            Console.WriteLine($"{result.ResultIndex}/{result.RowIndex}: {result.Value}");
        }
    }
}
```

Both `RelationalDatabase` and `RelationalSession` expose these overloads. Enumeration advances to the next set through the provider's `NextResultAsync` without prefetching later sets. A provider and command must support the intended multiple-result behavior; SQL syntax and cancellation behavior are provider-specific. The reader, command and connection remain in use until enumeration completes or the enumerator is disposed. Within a transaction, enumerate and dispose the result before the session callback returns, and do not overlap another session operation. Cancellation and failures can occur after earlier rows were yielded.

## Project typed rows

`QueryAsync<T>` calls a caller-supplied projector for each current `IDataRecord`. Read the required values and create an independent result in the callback. Do not retain the record because the reader advances after the callback. Handle database nulls and provider-specific CLR types explicitly. This approach uses ordinary delegates and does not require reflection-based mapping.

```csharp
using ReactiveDB;

namespace Examples;

public static class TypedQueryExample
{
    public sealed record Reading(long Sequence, double? Temperature);

    public static async Task PrintAsync(RelationalDatabase database, string device, CancellationToken token)
    {
        await foreach (var reading in database.QueryAsync(
            static command => command.CommandText = """
                SELECT seq, temperature FROM readings
                WHERE device = @device ORDER BY seq
                """,
            new Dictionary<string, object?> { ["@device"] = device },
            static row => new Reading(row.GetInt64(0), row.IsDBNull(1) ? null : row.GetDouble(1)),
            token))
        {
            Console.WriteLine($"{reading.Sequence} {reading.Temperature}");
        }
    }
}
```

For a SQLite table or view, the typed `SqliteLive.ReadTableAsync<T>` overload projects each row. Pass a nonempty list of literal column names to select only those columns in the specified order. Schema, table, and column names are quoted separately. The overload without a column list reads all columns. Neither overload guarantees row order.

```csharp
using ReactiveDB;

namespace Examples;

public static class TypedTableExample
{
    private static readonly string[] SelectedColumns = ["seq", "temperature"];

    public sealed record Reading(long Sequence, double? Temperature);

    public static async Task PrintAsync(RelationalDatabase database, CancellationToken token)
    {
        await foreach (var reading in SqliteLive.ReadTableAsync(
            database, "readings", "main", SelectedColumns,
            static row => new Reading(row.GetInt64(0), row.IsDBNull(1) ? null : row.GetDouble(1)),
            token))
        {
            Console.WriteLine($"{reading.Sequence} {reading.Temperature}");
        }
    }
}
```

## Write and read a SQLite measurement

Supply a factory for a fresh, closed SQLite connection to a persistent file. For example, an application using Microsoft.Data.Sqlite can pass `() => new SqliteConnection(connectionString)`. The table uses a device and sequence number as its key so replaying a measurement cannot add a second row.

```csharp
using System.Data.Common;
using ReactiveDB;

namespace Examples;

public static class StoreReadingExample
{
    public static async Task StoreReadingAsync(
        Func<DbConnection> createConnection,
        string device,
        long sequence,
        double temperature,
        CancellationToken token)
    {
        var database = SqliteLive.Connect(createConnection);
        await database.ExecuteAsync(
            static command => command.CommandText = """
                CREATE TABLE IF NOT EXISTS readings (
                    device TEXT NOT NULL, seq INTEGER NOT NULL,
                    temperature REAL NOT NULL, PRIMARY KEY (device, seq)
                )
                """,
            null, token);

        await database.ExecuteAsync(
            static command => command.CommandText = """
                INSERT INTO readings(device, seq, temperature)
                VALUES (@device, @seq, @temperature)
                ON CONFLICT(device, seq) DO NOTHING
                """,
            new Dictionary<string, object?>
            {
                ["@device"] = device,
                ["@seq"] = sequence,
                ["@temperature"] = temperature,
            },
            token);

        await foreach (var row in database.QueryAsync(
            static command => command.CommandText = """
                SELECT seq, temperature FROM readings
                WHERE device = @device ORDER BY seq DESC LIMIT 10
                """,
            new Dictionary<string, object?> { ["@device"] = device },
            token))
        {
            Console.WriteLine($"{row["seq"]} {row["temperature"]}");
        }
    }
}
```

Create the table once during initialization in a long-running service. Group related writes in one transaction to reduce commit overhead. The callback runs trusted application code. Keep the connection assigned by the session and use fixed SQL with bound parameters. A SQLite provider retains SQLite's own locking and concurrency rules.

## Transactions

`TransactionAsync` opens one connection and passes a scoped `RelationalSession` to a callback. The callback must await all operations and finish all query enumeration before returning. Use session operations sequentially; do not retain the session for later or run overlapping operations on it. Successful completion with no active operations commits. Commands or readers still active when the callback ends force rollback. Failure or cancellation also attempts rollback; rollback failure may be reported alongside the original failure.

```csharp
using System.Data.Common;
using ReactiveDB;

namespace Examples;

public static class ExecutePairExample
{
    public static Task ExecutePairAsync(
        RelationalDatabase database,
        Action<DbCommand> configureFirst,
        IReadOnlyDictionary<string, object?> firstParameters,
        Action<DbCommand> configureSecond,
        IReadOnlyDictionary<string, object?> secondParameters,
        CancellationToken cancellationToken) =>
        database.TransactionAsync(async (session, token) =>
        {
            await session.ExecuteAsync(configureFirst, firstParameters, token);
            await session.ExecuteAsync(configureSecond, secondParameters, token);
        }, cancellationToken);
}
```

Complete each operation and dispose each reader before the transaction callback returns. The session rejects overlapping commands and rolls back if the callback leaves an operation active. Separate database operations use separate connections. SQLite attachments, temporary tables, and private in-memory databases are connection-scoped: configure every factory-created connection appropriately, or use a suitable shared database configuration maintained by your application. Do not assume settings from one operation carry into another.

To request a particular provider-supported isolation level, use the overload taking `System.Data.IsolationLevel`. The original overload uses `IsolationLevel.Unspecified`. The provider controls supported levels and their actual database semantics.

```csharp
using System.Data;
using System.Data.Common;
using ReactiveDB;

namespace Examples;

public static class IsolatedWriteExample
{
    public static Task ExecuteAsync(RelationalDatabase database, Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?> parameters, CancellationToken token) =>
        database.TransactionAsync(IsolationLevel.Serializable, async (session, transactionToken) =>
        {
            await session.ExecuteAsync(configure, parameters, transactionToken);
        }, token);
}
```

### Savepoints

Within a transaction, `session.SavepointAsync(action, cancellationToken)` creates a savepoint and passes a child `RelationalSession` to the callback. The child shares the connection and transaction and can create nested savepoints. Use only the child while its callback is active. The parent is held exclusively until that scope finishes. Await all child operations and dispose its readers before returning. The child expires when its callback ends. The parent can then be used again.

```csharp
using System.Data;
using System.Data.Common;
using ReactiveDB;

namespace Examples;

public static class SavepointExample
{
    public static Task ExecuteAsync(RelationalDatabase database, Action<DbCommand> first,
        Action<DbCommand> second, CancellationToken token) =>
        database.TransactionAsync(IsolationLevel.Serializable, async (session, transactionToken) =>
        {
            await session.ExecuteAsync(first, null, transactionToken);
            await session.SavepointAsync(async (child, childToken) =>
            {
                await child.ExecuteAsync(second, null, childToken);
            }, transactionToken);
        }, token);
}
```

ReactiveDB generates savepoint names. MySQL uses the named savepoint APIs even when its capability flag is false. For SQL Server drivers that omit this flag, ReactiveDB binds the generated name to `SAVE TRANSACTION` and `ROLLBACK TRANSACTION`. SQL Server keeps successful savepoints until the outer transaction ends. See [live server tests](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/ServerProviderTests.md) for the tested configurations. Releasing a successful child leaves the final commit to the outer transaction. If the callback fails or is canceled, the operation attempts to restore the savepoint and release it where supported using uncanceled cleanup tokens. If restoration and release succeed, the caller may handle the callback failure and continue the parent transaction. If savepoint creation or cleanup fails, the outer transaction must roll back even if the failure is caught. Cleanup failures can be reported alongside the original error. A provider without savepoint support raises `NotSupportedException`.

## Prepared transaction writes

Use [scalar commands](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/RelationalScalars.md) for a single value per query or per prepared input. Use [returning batches](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/ReturningBatches.md) when you need generated keys or updated values from each input. Choose `ExecuteBatchAsync` when the number of executed commands is enough.

`RelationalSession.ExecuteBatchAsync<T>` prepares one command and executes it once for each row from an asynchronous sequence. Configure the SQL and reusable parameters once, then bind every row using the callback. Parameter values are reset to database null before each bind. The return value counts successfully executed commands, not affected rows. Preparation and type support depend on the selected provider.

For a standalone atomic batch, `RelationalDatabase.ExecuteBatchAsync<T>` takes the same configure, rows, bind and cancellation arguments. It opens its own connection and transaction, commits after the entire sequence succeeds, and attempts rollback on failure or cancellation. Its `Task<long>` result is the executed-command count. Use the session form when the batch must share a transaction with other operations.

```csharp
using System.Data.Common;
using ReactiveDB;

namespace Examples;

public static class AtomicBatchExample
{
    public static Task<long> ExecuteAsync<T>(RelationalDatabase database,
        Action<DbCommand> configure, IAsyncEnumerable<T> rows,
        Action<DbParameterCollection, T> bind, CancellationToken token) =>
        database.ExecuteBatchAsync(configure, rows, bind, token);
}
```

```csharp
using System.Data;
using System.Data.Common;
using ReactiveDB;

namespace Examples;

public static class PreparedReadingsExample
{
    public sealed record Reading(string Device, long Sequence, double? Temperature);

    public static Task StoreAsync(
        RelationalDatabase database, IAsyncEnumerable<Reading> readings, CancellationToken token) =>
        database.TransactionAsync(async (session, cancellationToken) =>
        {
            await session.ExecuteBatchAsync(
                static command =>
                {
                    command.CommandText = """
                        INSERT INTO readings(device, seq, temperature)
                        VALUES (@device, @seq, @temperature)
                        """;
                    AddParameter(command, "@device", DbType.String);
                    AddParameter(command, "@seq", DbType.Int64);
                    AddParameter(command, "@temperature", DbType.Double);
                },
                readings,
                static (parameters, reading) =>
                {
                    parameters["@device"].Value = reading.Device;
                    parameters["@seq"].Value = reading.Sequence;
                    parameters["@temperature"].Value = (object?)reading.Temperature ?? DBNull.Value;
                },
                cancellationToken);
        }, token);

    private static void AddParameter(DbCommand command, string name, DbType type)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = DBNull.Value;
        command.Parameters.Add(parameter);
    }
}
```

The example expects a table that permits null temperatures. All input enumeration and command execution complete within the transaction callback. An exception or cancellation causes the transaction to attempt rollback under the rules above.

## SQLite snapshots and migration

`SqliteLive` queries a live SQLite database through your provider. The standalone SQLite file/snapshot facilities in the core package read supplied SQLite content without turning it into a provider-backed live connection. Choose the live adapter for provider SQL, transactional writes, or querying the active database. Choose snapshot import when processing an explicitly acquired, consistent file snapshot. Neither path automatically subscribes to future source changes.

`SqliteLiveMigration.ImportAsync` copies live table rows into an explicitly mapped typed ReactiveDB table. It does not copy source CHECK constraints. Apply domain validation in the converter or use [snapshot catalog migration](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/SqliteCatalogMigration.md) for supported SQL checks. Pass the schema and table together as a tuple. Supply the destination `Database` or `DatabaseFile`, source handle, source table name, registered `TableDefinition<TKey, TRow>`, converter, and cancellation token. The converter must explicitly handle provider value types and nulls and return independent immutable rows. For an existing typed destination, this helper leaves all domain choices with the caller:

```csharp
using ReactiveDB;

namespace Examples;

public static class ImportLiveExample
{
    public static ValueTask<SqliteMigrationResult> ImportLiveAsync<TKey, TRow>(
        Database destination,
        RelationalDatabase source,
        string sourceTable,
        TableDefinition<TKey, TRow> definition,
        Func<IReadOnlyDictionary<string, object?>, TRow> convert,
        CancellationToken cancellationToken)
        where TKey : notnull =>
        SqliteLiveMigration.ImportAsync(
            destination, source, ("main", sourceTable), definition, convert, options: null,
            cancellationToken: cancellationToken);
}
```

Atomic destination publication is the default. Nonatomic batching can retain previously committed batches after failure or cancellation. Destination atomicity does not establish a distributed transaction with the source. Source enumeration must not depend on the destination writer. The source handle remains caller-owned. See [SQLite migration](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/SqliteMigration.md) for typed mapping and migration settings.

### Projected live import

Use typed accessors inside the converter to avoid allocating a dictionary per
row. Map by ordinal only when the source column order is known. The record is
valid only for the duration of the callback.

```csharp
using System.Data;
using ReactiveDB;

namespace Examples;

public static class ProjectedImportExample
{
    public static ValueTask<SqliteMigrationResult> ImportProjectedAsync<TKey, TRow>(
        Database destination,
        RelationalDatabase source,
        string table,
        TableDefinition<TKey, TRow> definition,
        Func<IDataRecord, TRow> convert,
        CancellationToken token)
        where TKey : notnull =>
        SqliteLiveMigration.ImportProjectedAsync(
            destination, source, ("main", table), definition, convert, options: null,
            cancellationToken: token);
}
```

## Scan a live table

`SqliteLive`, `PostgreSqlLive`, `MySqlLive` and `SqlServerLive` provide `ScanAsync` for projected, filtered and ordered table or view reads. Pass the database, literal table and schema names, a `RelationalScan` and a cancellation token. MySQL also accepts a null schema to select the current database. The adapter quotes identifiers for its provider and binds filter and paging values as parameters. SQL executes on the live provider and follows its comparison, collation and transaction semantics.

`Columns` selects top-level columns in the given order. Its default, null, selects all columns. An empty list is invalid. `Filters` combines `RelationalFilter` comparisons with AND. The supported comparisons are `Equal`, `NotEqual`, `LessThan`, `LessThanOrEqual`, `GreaterThan` and `GreaterThanOrEqual`. Equality and inequality with null or `DBNull` use `IS NULL` and `IS NOT NULL`; other comparisons with null are invalid. `OrderBy` specifies ordered `RelationalOrder` keys and direction. `Offset` defaults to zero and must be nonnegative; a positive offset requires at least one ordering key. `Limit` defaults to null and, when supplied, must be positive. A limit alone does not require ordering. Use an order that breaks ties when repeatable paging matters.

This SQLite example reads a page of dictionaries. It expects `readings` to have `device`, `seq` and `temperature` columns.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class ScanDictionaryExample
{
    public static async Task PrintAsync(RelationalDatabase database, string device, CancellationToken token)
    {
        var options = new RelationalScan
        {
            Columns = ["seq", "temperature"],
            Filters = [new RelationalFilter("device", RelationalComparison.Equal, device)],
            OrderBy = [new RelationalOrder("seq", false)],
            Offset = 100,
            Limit = 50
        };

        await foreach (var row in SqliteLive.ScanAsync(database, "readings", "main", options, token))
        {
            Console.WriteLine($"{row["seq"]}: {row["temperature"]}");
        }
    }
}
```

The generic overload accepts a projector before the token. It receives the current `IDataRecord`; copy the values during the callback and handle provider types and database nulls explicitly. With the example's selected columns, ordinal zero is `seq` and ordinal one is `temperature`.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class ScanTypedExample
{
    public sealed record Reading(long Sequence, double? Temperature);

    public static async Task PrintAsync(RelationalDatabase database, CancellationToken token)
    {
        var options = new RelationalScan
        {
            Columns = ["seq", "temperature"],
            OrderBy = [new RelationalOrder("seq", false)],
            Limit = 50
        };

        await foreach (var reading in SqliteLive.ScanAsync(database, "readings", "main", options,
            static row => new Reading(row.GetInt64(0), row.IsDBNull(1) ? null : row.GetDouble(1)), token))
        {
            Console.WriteLine($"{reading.Sequence}: {reading.Temperature}");
        }
    }
}
```

Scan options are validated and their lists are captured when `ScanAsync` is called, before opening a connection. Identifiers must be nonblank and contain no NUL characters. Duplicate selected columns or ordering keys, null lists or entries, invalid comparisons and invalid ranges are rejected. The sequence holds its reader and connection during enumeration. Dispose the enumerator when stopping early. Cancellation is passed to the provider, whose behavior determines interruption.

Dictionary rows use case-insensitive names. If the provider returns two names that differ only by case, use a typed projection by ordinal. The scan captures parameter references, so keep mutable values such as binary buffers unchanged until enumeration ends. Each enumeration uses a fresh connection. Even with a unique ordering key, concurrent writes can change page boundaries between scans.

### Keyset pagination

Set `RelationalScan.After` or `Before` to an exclusive tuple of boundary values in `OrderBy` order. Each supplied tuple must have exactly one value per ordering key, with 1 through 32 keys. Both bounds can be supplied to select an interval. They combine with the existing filters, and `Offset` must be zero. `Limit` remains available. Invalid tuples or a nonzero offset are rejected when `ScanAsync` is called, before a connection is opened.

The following example reads successive pages in SQLite. It assumes `(seq, device)` is a unique, stable ordering key and both columns are available in the result. The last returned key becomes the next page's exclusive `After` boundary.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using ReactiveDB;

namespace Examples;

public static class SeekPagesExample
{
    public static async Task PrintAsync(RelationalDatabase database, CancellationToken token)
    {
        object?[]? after = null;
        const int pageSize = 50;
        while (true)
        {
            var options = new RelationalScan
            {
                Columns = ["seq", "device", "temperature"],
                OrderBy = [new RelationalOrder("seq", false), new RelationalOrder("device", false)],
                After = after,
                Limit = pageSize
            };

            var count = 0;
            await foreach (var row in SqliteLive.ScanAsync(database, "readings", "main", options, token))
            {
                Console.WriteLine($"{row["seq"]}: {row["device"]} {row["temperature"]}");
                if (++count == pageSize)
                {
                    after = [row["seq"], row["device"]];
                }
            }

            if (count < pageSize)
            {
                break;
            }
        }
    }
}
```

Comparisons are lexicographic and follow each key's ascending or descending direction. `Before` selects keys earlier in that order and does not reverse the returned rows. When using `Before` with a limit, account for that ordering when choosing which page to request. Filters apply in addition to the bounds, and values are bound as parameters. Use a unique tie-breaker as the final key because an exclusive boundary cannot distinguish rows whose complete ordering keys compare equal.

Null and `DBNull` boundary values mean SQL null. [PostgreSQL](https://www.postgresql.org/docs/current/queries-order.html) treats null as high for these bounds. [SQLite](https://www.sqlite.org/lang_select.html), [MySQL](https://dev.mysql.com/doc/refman/8.4/en/working-with-null.html) and [SQL Server](https://learn.microsoft.com/en-us/sql/t-sql/queries/select-order-by-clause-transact-sql) treat it as low. Thus an ascending PostgreSQL order puts nulls after non-null values, while an ascending order on the other three puts them before non-null values. Descending order reverses that placement. Boundary comparisons and equality handle null explicitly, while the provider's collation and type comparison rules still apply to non-null values.

Keyset pagination avoids using a growing offset, but separate scan enumerations open separate connections and do not provide a shared snapshot. Concurrent inserts, deletes or updates to ordering keys can change what later pages return. For a consistent traversal, arrange an appropriate provider-supported snapshot or other application-level consistency strategy. Keep captured mutable boundary values unchanged until enumeration completes.

## Measuring projection allocations

Run `RelationalProjectionBenchmarks` to compare typed results with dictionaries.
On Windows x64 with .NET 10, the short in-process run allocated 125.41 KB for
1,024 typed rows and 293.63 KB for the same dictionary rows. Both cases
materialized an array from a three-column in-memory provider reader. The
fixture checks each result before measuring. This isolates row materialization
and excludes disk access, network transport and server execution.

## Provider compatibility

The adapters are managed integration code over `DbConnection`; they are not database engines or replacements for the selected provider. Provider SQL support, server versions, parameter syntax, conversions, connection security, async behavior, trimming, and Native AOT compatibility must be verified for your chosen provider and deployment. Managed adapter code alone does not establish those properties for a provider or its native dependencies.
