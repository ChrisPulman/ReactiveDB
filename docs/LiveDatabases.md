# Live databases

The optional `ReactiveDB.Sqlite`, `ReactiveDB.PostgreSql`, `ReactiveDB.MySql`, and `ReactiveDB.SqlServer` packages expose live database operations over `ReactiveDB.Relational`. These are development APIs until included in a published release. Use project references from a matching checkout while developing; check the release contents before adding package references.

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

`ExecuteAsync(configure, parameters, cancellationToken)` returns the provider's affected-row count. Query enumeration holds the reader, command, and connection until completion or disposal. `await foreach` disposes the enumerator on `break` or exceptions; manually obtained enumerators must also be disposed. Queries execute when enumerated. For example, a caller can pass `static command => command.CommandText = "SELECT 1 AS value"` as the configure argument and null parameters.

Cancellation is passed to connection opening, commands, and row reads. Actual interruption depends on the provider. A cancellation request is not proof that a remote write never happened; reconcile application state before retrying writes.

## Write and read a SQLite measurement

Supply a factory for a fresh, closed SQLite connection to a persistent file. For example, an application using Microsoft.Data.Sqlite can pass `() => new SqliteConnection(connectionString)`. The table uses a device and sequence number as its key so replaying a measurement cannot add a second row.

```csharp
using System.Data.Common;
using ReactiveDB;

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

## SQLite snapshots and migration

`SqliteLive` queries a live SQLite database through your provider. The standalone SQLite file/snapshot facilities in the core package read supplied SQLite content without turning it into a provider-backed live connection. Choose the live adapter for provider SQL, transactional writes, or querying the active database. Choose snapshot import when processing an explicitly acquired, consistent file snapshot. Neither path automatically subscribes to future source changes.

`SqliteLiveMigration.ImportAsync` copies live table rows into an explicitly mapped typed ReactiveDB table. Pass the schema and table together as a tuple. Supply the destination `Database` or `DatabaseFile`, source handle, source table name, registered `TableDefinition<TKey, TRow>`, converter, and cancellation token. The converter must explicitly handle provider value types and nulls and return independent immutable rows. For an existing typed destination, this helper leaves all domain choices with the caller:

```csharp
using ReactiveDB;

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

Atomic destination publication is the default. Nonatomic batching can retain previously committed batches after failure or cancellation. Destination atomicity does not establish a distributed transaction with the source. Source enumeration must not depend on the destination writer. The source handle remains caller-owned. See [SQLite migration](SqliteMigration.md) for typed mapping and migration settings.

## Provider compatibility

The adapters are managed integration code over `DbConnection`; they are not database engines or replacements for the selected provider. Provider SQL support, server versions, parameter syntax, conversions, connection security, async behavior, trimming, and Native AOT compatibility must be verified for your chosen provider and deployment. Managed adapter code alone does not establish those properties for a provider or its native dependencies.
